using System.Text;
using System.Xml.Linq;
using NexVoce.Domain.Entities;
using NexVoce.Infrastructure.Export;

namespace NexVoce.Tests;

public class ExportTests
{
    private static (Invoice Invoice, CompanyProfile Company) CreateSampleData()
    {
        var company = new CompanyProfile
        {
            CompanyName = "Trasporti Demo S.r.l.",
            VatNumber = "12345678901",
            TaxCode = "RSSMRA80A01H501U",
            RegimeFiscale = "RF01",
            AddressLine1 = "Via Roma 1",
            City = "Milano",
            Province = "MI",
            PostalCode = "20100",
            Country = "IT",
            Iban = "IT60X0542811101000000123456",
            PaymentMethodCode = "MP05",
            PaymentMethodDescription = "Bonifico bancario"
        };

        var client = new Client
        {
            Name = "Cliente Demo S.p.A.",
            VatNumber = "98765432109",
            SdiCode = "0000000",
            PecEmail = "cliente.demo@pec.example.com",
            AddressLine1 = "Via Milano 10",
            City = "Torino",
            Province = "TO",
            PostalCode = "10100",
            Country = "IT",
            TimeZoneId = "Europe/Rome"
        };

        var invoice = new Invoice
        {
            Id = 42,
            InvoiceNumber = "09/26",
            OrderNumber = "4502148009",
            Client = client,
            IssueDateUtc = new DateTime(2026, 9, 30, 12, 0, 0, DateTimeKind.Utc),
            IsCourtesyCopy = true,
            CurrencyCode = "EUR",
            DiscountPercent = 2m,
            VatRatePercent = 22m,
            PaymentMethodCode = "MP05",
            PaymentMethodDescription = "Bonifico bancario",
            Iban = company.Iban,
            Lines =
            [
                new InvoiceLine
                {
                    SortOrder = 1,
                    ItemName = "Km",
                    Description = "01/09/2026\nB.N.812624662/63\nPartenza - Macerata (2 SC)",
                    Quantity = 1m,
                    UnitPrice = 1550m
                },
                new InvoiceLine
                {
                    SortOrder = 2,
                    ItemName = "Km",
                    Description = "03/09/2026\nB.N.812624980/81/82\nPartenza - Pescara (2 SC)",
                    Quantity = 1m,
                    UnitPrice = 1060m
                }
            ]
        };

        return (invoice, company);
    }

    [Fact]
    public void PdfGenerator_ProducesValidPdf_ForDetailedAndAggregatedModes()
    {
        var (invoice, company) = CreateSampleData();
        var gen = new InvoicePdfGenerator();

        var detailedBytes = gen.GeneratePdf(invoice, company);
        Assert.True(detailedBytes.Length > 1000);
        Assert.Equal("%PDF-", Encoding.ASCII.GetString(detailedBytes, 0, 5));

        invoice.IsCourtesyCopy = false;
        var aggregatedBytes = gen.GeneratePdf(invoice, company);
        Assert.True(aggregatedBytes.Length > 1000);
        Assert.Equal("%PDF-", Encoding.ASCII.GetString(aggregatedBytes, 0, 5));
    }

    [Fact]
    public void FatturaPaXmlGenerator_ProducesValidFpr12WithMandatoryNodes()
    {
        var (invoice, company) = CreateSampleData();
        var gen = new FatturaPaXmlGenerator();

        var xml = gen.GenerateXml(invoice, company);
        var doc = XDocument.Parse(xml);

        Assert.NotNull(doc.Root);
        Assert.Equal("FPR12", doc.Root!.Attribute("versione")?.Value);

        var header = doc.Root.Element("FatturaElettronicaHeader");
        var body = doc.Root.Element("FatturaElettronicaBody");
        Assert.NotNull(header);
        Assert.NotNull(body);

        Assert.Equal("FPR12", header!.Element("DatiTrasmissione")!.Element("FormatoTrasmissione")!.Value);
        Assert.Equal("cliente.demo@pec.example.com", header.Element("DatiTrasmissione")!.Element("PECDestinatario")!.Value);
        Assert.Equal("12345678901", header.Element("CedentePrestatore")!.Element("DatiAnagrafici")!.Element("IdFiscaleIVA")!.Element("IdCodice")!.Value);
        Assert.Equal("98765432109", header.Element("CessionarioCommittente")!.Element("DatiAnagrafici")!.Element("IdFiscaleIVA")!.Element("IdCodice")!.Value);

        Assert.Equal("4502148009", body!.Element("DatiGenerali")!.Element("DatiOrdineAcquisto")!.Element("IdDocumento")!.Value);
        Assert.Equal(2, body.Element("DatiBeniServizi")!.Elements("DettaglioLinee").Count());
        Assert.NotNull(body.Element("DatiBeniServizi")!.Element("DatiRiepilogo"));
        Assert.Equal("IT60X0542811101000000123456", body.Element("DatiPagamento")!.Element("DettaglioPagamento")!.Element("IBAN")!.Value);
    }

    [Fact]
    public void FatturaPaXmlGenerator_ConvertsDateToClientTimezone_HandlesFixedDiscountAndVatNature()
    {
        var (invoice, company) = CreateSampleData();
        // 23:00 UTC on Sep 30 is 01:00 on Oct 1 in Europe/Rome (UTC+2)
        invoice.IssueDateUtc = new DateTime(2026, 9, 30, 23, 0, 0, DateTimeKind.Utc);
        invoice.DiscountAmount = 50m;
        invoice.VatRatePercent = 0m;
        invoice.VatNature = "N3.1";
        invoice.Client!.SdiCode = "123"; // invalid short SDI code should normalize to 0000000

        var gen = new FatturaPaXmlGenerator();
        var xml = gen.GenerateXml(invoice, company);
        var doc = XDocument.Parse(xml);

        var header = doc.Root!.Element("FatturaElettronicaHeader")!;
        var body = doc.Root!.Element("FatturaElettronicaBody")!;
        var datiGenDoc = body.Element("DatiGenerali")!.Element("DatiGeneraliDocumento")!;
        var riepilogo = body.Element("DatiBeniServizi")!.Element("DatiRiepilogo")!;

        Assert.Equal("0000000", header.Element("DatiTrasmissione")!.Element("CodiceDestinatario")!.Value);
        Assert.Equal("2026-10-01", datiGenDoc.Element("Data")!.Value);
        Assert.Contains(datiGenDoc.Elements("ScontoMaggiorazione"),
            x => x.Element("Tipo")?.Value == "SC" && x.Element("Importo")?.Value == "50.00");
        Assert.Equal("N3.1", riepilogo.Element("Natura")!.Value);
        Assert.Null(riepilogo.Element("EsigibilitaIVA"));

        // Also ensure PDF renders cleanly with fixed discount
        var pdfBytes = new InvoicePdfGenerator().GeneratePdf(invoice, company);
        Assert.True(pdfBytes.Length > 1000);
    }

    [Fact]
    public void ExportGenerators_HandleNullAndMissingOptionalFields_WithoutThrowing()
    {
        var company = new CompanyProfile
        {
            CompanyName = null!,
            VatNumber = null!,
            TaxCode = null!,
            RegimeFiscale = null!,
            AddressLine1 = null!,
            AddressLine2 = null,
            City = null!,
            Province = null!,
            PostalCode = null!,
            Country = null!,
            Iban = null,
            LogoPath = "/nonexistent/logo.png"
        };

        var invoice = new Invoice
        {
            Id = 99,
            InvoiceNumber = null!,
            OrderNumber = null,
            Client = null,
            IssueDateUtc = new DateTime(2026, 10, 15, 10, 0, 0, DateTimeKind.Utc),
            IsCourtesyCopy = false,
            CurrencyCode = null!,
            SurchargeValue = 25m,
            SurchargeDescription = null,
            Notes = null,
            Iban = null,
            PaymentMethodCode = null!,
            PaymentMethodDescription = null!,
            Lines =
            [
                new InvoiceLine
                {
                    SortOrder = 1,
                    ItemName = null!,
                    Description = null!,
                    Quantity = 1m,
                    UnitPrice = 100m
                }
            ]
        };

        var pdfGen = new InvoicePdfGenerator();
        var pdfAggregated = pdfGen.GeneratePdf(invoice, company);
        Assert.True(pdfAggregated.Length > 500);
        Assert.Equal("%PDF-", Encoding.ASCII.GetString(pdfAggregated, 0, 5));

        invoice.IsCourtesyCopy = true;
        var pdfDetailed = pdfGen.GeneratePdf(invoice, company);
        Assert.True(pdfDetailed.Length > 500);

        var xmlGen = new FatturaPaXmlGenerator();
        var xml = xmlGen.GenerateXml(invoice, company);
        var doc = XDocument.Parse(xml);
        Assert.NotNull(doc.Root);
        Assert.Equal("FPR12", doc.Root!.Attribute("versione")?.Value);
        Assert.Equal("Servizio", doc.Root.Element("FatturaElettronicaBody")!
            .Element("DatiBeniServizi")!.Element("DettaglioLinee")!.Element("Descrizione")!.Value);
    }

    [Fact]
    public void FatturaPaXmlGenerator_EmitsFallbackLine_WhenInvoiceHasZeroLines()
    {
        var (invoice, company) = CreateSampleData();
        invoice.Lines.Clear();

        var xml = new FatturaPaXmlGenerator().GenerateXml(invoice, company);
        var doc = XDocument.Parse(xml);
        var lines = doc.Root!.Element("FatturaElettronicaBody")!
            .Element("DatiBeniServizi")!.Elements("DettaglioLinee").ToList();

        Assert.Single(lines);
        Assert.Equal("1", lines[0].Element("NumeroLinea")!.Value);
        Assert.Equal("0.00", lines[0].Element("PrezzoTotale")!.Value);

        var pdfBytes = new InvoicePdfGenerator().GeneratePdf(invoice, company);
        Assert.True(pdfBytes.Length > 500);
        Assert.Equal("%PDF-", Encoding.ASCII.GetString(pdfBytes, 0, 5));
    }
}
