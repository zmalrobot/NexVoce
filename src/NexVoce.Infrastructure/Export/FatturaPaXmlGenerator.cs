using System.Globalization;
using System.Text;
using System.Xml.Linq;
using NexVoce.Domain.Entities;
using NexVoce.Domain.Services;

namespace NexVoce.Infrastructure.Export;

public interface IFatturaPaXmlGenerator
{
    string GenerateXml(Invoice invoice, CompanyProfile company);
}

public class FatturaPaXmlGenerator : IFatturaPaXmlGenerator
{
    private static readonly XNamespace NsP = "http://ivaservizi.agenziaentrate.gov.it/docs/xsd/fatture/v1.2";
    private static readonly XNamespace NsDs = "http://www.w3.org/2000/09/xmldsig#";
    private static readonly XNamespace NsXsi = "http://www.w3.org/2001/XMLSchema-instance";

    public string GenerateXml(Invoice invoice, CompanyProfile company)
    {
        InvoiceCalculator.Calculate(invoice);

        var client = invoice.Client ?? new Client { Name = "Cliente", Country = "IT", SdiCode = "0000000" };
        var issuerVat = CleanVat(company.VatNumber);
        var clientVat = CleanVat(client.VatNumber);
        var issuerCountry = CleanCountry(company.Country);
        var clientCountry = CleanCountry(client.Country);
        var sdiCode = NormalizeSdiCode(client.SdiCode, clientCountry);
        var progressivo = $"{invoice.Id:D5}";
        var issueDateLocal = ConvertToClientDate(invoice.IssueDateUtc, client.TimeZoneId);

        string Dec(decimal v) => v.ToString("0.00", CultureInfo.InvariantCulture);

        // DatiTrasmissione
        var datiTrasmissione = new XElement("DatiTrasmissione",
            new XElement("IdTrasmittente",
                new XElement("IdPaese", issuerCountry),
                new XElement("IdCodice", string.IsNullOrWhiteSpace(issuerVat) ? "00000000000" : issuerVat)),
            new XElement("ProgressivoInvio", progressivo),
            new XElement("FormatoTrasmissione", "FPR12"),
            new XElement("CodiceDestinatario", sdiCode));

        if (sdiCode == "0000000" && !string.IsNullOrWhiteSpace(client.PecEmail))
        {
            datiTrasmissione.Add(new XElement("PECDestinatario", client.PecEmail.Trim()));
        }

        // CedentePrestatore
        var cedenteAnag = new XElement("DatiAnagrafici",
            new XElement("IdFiscaleIVA",
                new XElement("IdPaese", issuerCountry),
                new XElement("IdCodice", string.IsNullOrWhiteSpace(issuerVat) ? "00000000000" : issuerVat)));
        if (!string.IsNullOrWhiteSpace(company.TaxCode))
            cedenteAnag.Add(new XElement("CodiceFiscale", company.TaxCode.Trim().ToUpperInvariant()));
        cedenteAnag.Add(
            new XElement("Anagrafica",
                new XElement("Denominazione", Truncate(OrFallback(company.CompanyName, "N/D"), 80))),
            new XElement("RegimeFiscale", string.IsNullOrWhiteSpace(company.RegimeFiscale) ? "RF01" : company.RegimeFiscale.Trim()));

        var cedenteSede = new XElement("Sede",
            new XElement("Indirizzo", Truncate(OrFallback(company.AddressLine1, "N/D"), 60)),
            new XElement("CAP", NormalizeCap(company.PostalCode)),
            new XElement("Comune", Truncate(OrFallback(company.City, "N/D"), 60)));
        if (!string.IsNullOrWhiteSpace(company.Province) && company.Province.Trim().Length == 2)
            cedenteSede.Add(new XElement("Provincia", company.Province.Trim().ToUpperInvariant()));
        cedenteSede.Add(new XElement("Nazione", issuerCountry));

        // CessionarioCommittente
        var cessionarioAnag = new XElement("DatiAnagrafici");
        if (!string.IsNullOrWhiteSpace(clientVat))
        {
            cessionarioAnag.Add(new XElement("IdFiscaleIVA",
                new XElement("IdPaese", clientCountry),
                new XElement("IdCodice", clientVat)));
        }
        if (!string.IsNullOrWhiteSpace(client.TaxCode))
        {
            cessionarioAnag.Add(new XElement("CodiceFiscale", client.TaxCode.Trim().ToUpperInvariant()));
        }
        cessionarioAnag.Add(new XElement("Anagrafica",
            new XElement("Denominazione", Truncate(OrFallback(client.Name, "Cliente"), 80))));

        var cessionarioSede = new XElement("Sede",
            new XElement("Indirizzo", Truncate(OrFallback(client.AddressLine1, "N/D"), 60)),
            new XElement("CAP", NormalizeCap(client.PostalCode)),
            new XElement("Comune", Truncate(OrFallback(client.City, "N/D"), 60)));
        if (!string.IsNullOrWhiteSpace(client.Province) && client.Province.Trim().Length == 2)
            cessionarioSede.Add(new XElement("Provincia", client.Province.Trim().ToUpperInvariant()));
        cessionarioSede.Add(new XElement("Nazione", clientCountry));

        // DatiGeneraliDocumento
        var datiGenDoc = new XElement("DatiGeneraliDocumento",
            new XElement("TipoDocumento", "TD01"),
            new XElement("Divisa", string.IsNullOrWhiteSpace(invoice.CurrencyCode) ? "EUR" : invoice.CurrencyCode.Trim().ToUpperInvariant()),
            new XElement("Data", issueDateLocal.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
            new XElement("Numero", Truncate(OrFallback(invoice.InvoiceNumber, "01"), 20)));

        if (invoice.DiscountPercent != 0)
        {
            datiGenDoc.Add(new XElement("ScontoMaggiorazione",
                new XElement("Tipo", "SC"),
                new XElement("Percentuale", Dec(invoice.DiscountPercent)),
                new XElement("Importo", Dec(invoice.DiscountValueCalculated))));
        }

        if (invoice.DiscountAmount != 0)
        {
            datiGenDoc.Add(new XElement("ScontoMaggiorazione",
                new XElement("Tipo", "SC"),
                new XElement("Importo", Dec(invoice.DiscountAmount))));
        }

        if (invoice.SurchargeValue != 0)
        {
            datiGenDoc.Add(new XElement("ScontoMaggiorazione",
                new XElement("Tipo", "MG"),
                new XElement("Importo", Dec(invoice.SurchargeValue))));
        }

        if (invoice.SurchargePercent != 0)
        {
            datiGenDoc.Add(new XElement("ScontoMaggiorazione",
                new XElement("Tipo", "MG"),
                new XElement("Percentuale", Dec(invoice.SurchargePercent)),
                new XElement("Importo", Dec(invoice.SurchargePercentCalculated))));
        }

        datiGenDoc.Add(new XElement("ImportoTotaleDocumento", Dec(invoice.TotalAmount)));
        if (invoice.RoundingEuro != 0)
            datiGenDoc.Add(new XElement("Arrotondamento", Dec(invoice.RoundingEuro)));
        if (!string.IsNullOrWhiteSpace(invoice.SurchargeDescription) && (invoice.SurchargeValue != 0 || invoice.SurchargePercent != 0))
            datiGenDoc.Add(new XElement("Causale", Truncate(invoice.SurchargeDescription.Trim(), 200)));

        var datiGenerali = new XElement("DatiGenerali", datiGenDoc);

        if (!string.IsNullOrWhiteSpace(invoice.OrderNumber))
        {
            datiGenerali.Add(new XElement("DatiOrdineAcquisto",
                new XElement("IdDocumento", Truncate(invoice.OrderNumber.Trim(), 20))));
        }

        // DatiBeniServizi
        var datiBeniServizi = new XElement("DatiBeniServizi");
        var lineNum = 1;
        var orderedLines = invoice.Lines
            .OrderBy(l => l.TripDateUtc ?? DateTime.MaxValue)
            .ThenBy(l => l.SortOrder)
            .ThenBy(l => l.Id)
            .ToList();
        if (orderedLines.Count == 0)
        {
            var fallbackLine = new XElement("DettaglioLinee",
                new XElement("NumeroLinea", 1),
                new XElement("Descrizione", "Prestazione di servizio"),
                new XElement("Quantita", Dec(1m)),
                new XElement("PrezzoUnitario", Dec(0m)),
                new XElement("PrezzoTotale", Dec(0m)),
                new XElement("AliquotaIVA", Dec(invoice.VatRatePercent)));
            if (invoice.VatRatePercent == 0 && !string.IsNullOrWhiteSpace(invoice.VatNature))
                fallbackLine.Add(new XElement("Natura", invoice.VatNature.Trim()));
            datiBeniServizi.Add(fallbackLine);
        }
        foreach (var line in orderedLines)
        {
            var itemName = OrFallback(line.ItemName, "Servizio");
            var formattedDesc = AgendaNormalizer.FormatLineDescriptionForExport(line.TripDateUtc, line.Description, invoice.Client?.TimeZoneId);
            var desc = string.IsNullOrWhiteSpace(formattedDesc)
                ? itemName
                : $"{itemName} - {formattedDesc.Replace("\r\n", " | ").Replace("\n", " | ")}";

            var dettaglio = new XElement("DettaglioLinee",
                new XElement("NumeroLinea", lineNum++),
                new XElement("Descrizione", Truncate(desc, 1000)),
                new XElement("Quantita", Dec(line.Quantity)),
                new XElement("PrezzoUnitario", Dec(line.UnitPrice)),
                new XElement("PrezzoTotale", Dec(line.LineTotal)),
                new XElement("AliquotaIVA", Dec(invoice.VatRatePercent)));

            if (invoice.VatRatePercent == 0 && !string.IsNullOrWhiteSpace(invoice.VatNature))
                dettaglio.Add(new XElement("Natura", invoice.VatNature.Trim()));

            datiBeniServizi.Add(dettaglio);
        }

        var riepilogo = new XElement("DatiRiepilogo",
            new XElement("AliquotaIVA", Dec(invoice.VatRatePercent)));
        var hasNatura = invoice.VatRatePercent == 0 && !string.IsNullOrWhiteSpace(invoice.VatNature);
        if (hasNatura)
            riepilogo.Add(new XElement("Natura", invoice.VatNature!.Trim()));
        riepilogo.Add(
            new XElement("ImponibileImporto", Dec(invoice.TaxableFinal)),
            new XElement("Imposta", Dec(invoice.VatAmount)));
        if (!hasNatura)
            riepilogo.Add(new XElement("EsigibilitaIVA", "I"));
        datiBeniServizi.Add(riepilogo);

        // DatiPagamento
        var dettaglioPag = new XElement("DettaglioPagamento",
            new XElement("ModalitaPagamento", string.IsNullOrWhiteSpace(invoice.PaymentMethodCode) ? "MP05" : invoice.PaymentMethodCode.Trim()),
            new XElement("ImportoPagamento", Dec(invoice.TotalAmount)));
        var iban = string.IsNullOrWhiteSpace(invoice.Iban) ? company.Iban : invoice.Iban;
        if (!string.IsNullOrWhiteSpace(iban))
            dettaglioPag.Add(new XElement("IBAN", iban.Replace(" ", "").Trim().ToUpperInvariant()));

        var datiPagamento = new XElement("DatiPagamento",
            new XElement("CondizioniPagamento", "TP02"),
            dettaglioPag);

        var root = new XElement(NsP + "FatturaElettronica",
            new XAttribute(XNamespace.Xmlns + "p", NsP.NamespaceName),
            new XAttribute(XNamespace.Xmlns + "ds", NsDs.NamespaceName),
            new XAttribute(XNamespace.Xmlns + "xsi", NsXsi.NamespaceName),
            new XAttribute("versione", "FPR12"),
            new XElement("FatturaElettronicaHeader",
                datiTrasmissione,
                new XElement("CedentePrestatore", cedenteAnag, cedenteSede),
                new XElement("CessionarioCommittente", cessionarioAnag, cessionarioSede)),
            new XElement("FatturaElettronicaBody",
                datiGenerali,
                datiBeniServizi,
                datiPagamento));

        var doc = new XDocument(new XDeclaration("1.0", "utf-8", null), root);
        using var sw = new Utf8StringWriter();
        doc.Save(sw);
        return sw.ToString();
    }

    private static string CleanVat(string? vat)
    {
        if (string.IsNullOrWhiteSpace(vat)) return string.Empty;
        var clean = vat.Replace(" ", "").Trim().ToUpperInvariant();
        if (clean.StartsWith("IT") && clean.Length > 2)
            clean = clean[2..];
        return clean;
    }

    private static string CleanCountry(string? country) =>
        string.IsNullOrWhiteSpace(country) ? "IT" : country.Trim().ToUpperInvariant()[..Math.Min(2, country.Trim().Length)];

    private static string NormalizeCap(string? cap)
    {
        var digits = new string((cap ?? string.Empty).Where(char.IsDigit).ToArray());
        return digits.Length == 5 ? digits : "00000";
    }

    private static string OrFallback(string? value, string fallback) =>
        string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();

    private static string NormalizeSdiCode(string? sdiCode, string country)
    {
        var clean = new string((sdiCode ?? string.Empty).Trim().ToUpperInvariant().Where(char.IsLetterOrDigit).ToArray());
        if (clean.Length is 6 or 7)
            return clean;
        return string.Equals(country, "IT", StringComparison.OrdinalIgnoreCase) ? "0000000" : "XXXXXXX";
    }

    private static DateTime ConvertToClientDate(DateTime utcDate, string? timeZoneId)
    {
        var utc = DateTime.SpecifyKind(utcDate, DateTimeKind.Utc);
        try
        {
            var tz = TimeZoneInfo.FindSystemTimeZoneById(string.IsNullOrWhiteSpace(timeZoneId) ? "Europe/Rome" : timeZoneId);
            return TimeZoneInfo.ConvertTimeFromUtc(utc, tz);
        }
        catch
        {
            return utc;
        }
    }

    private static string Truncate(string? value, int max)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        return value.Length <= max ? value : value[..max];
    }

    private sealed class Utf8StringWriter : StringWriter
    {
        public override Encoding Encoding => Encoding.UTF8;
    }
}
