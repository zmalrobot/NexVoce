using System.Globalization;
using NexVoce.Domain.Entities;
using NexVoce.Domain.Services;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace NexVoce.Infrastructure.Export;

public interface IInvoicePdfGenerator
{
    byte[] GeneratePdf(Invoice invoice, CompanyProfile company);
}

public class InvoicePdfGenerator : IInvoicePdfGenerator
{
    private static readonly CultureInfo ItCulture = CultureInfo.GetCultureInfo("it-IT");

    static InvoicePdfGenerator()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    public byte[] GeneratePdf(Invoice invoice, CompanyProfile company)
    {
        InvoiceCalculator.Calculate(invoice);

        var currencySymbol = (invoice.CurrencyCode ?? "EUR").ToUpperInvariant() switch
        {
            "USD" => "$",
            "GBP" => "£",
            "CHF" => "CHF ",
            _ => "€"
        };

        string Money(decimal v) => $"{currencySymbol}{v.ToString("N2", ItCulture)}";
        string Num(decimal v) => v.ToString("N2", ItCulture);

        var issueDateLocal = ConvertToClientDate(invoice.IssueDateUtc, invoice.Client?.TimeZoneId);
        var logoBytes = (!string.IsNullOrWhiteSpace(company.LogoPath) && File.Exists(company.LogoPath))
            ? File.ReadAllBytes(company.LogoPath)
            : null;

        var document = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.MarginHorizontal(32);
                page.MarginVertical(30);
                page.DefaultTextStyle(x => x.FontSize(9).FontColor("#1E293B"));

                page.Content().Column(col =>
                {
                    // Logo row
                    if (logoBytes is not null)
                    {
                        col.Item().PaddingBottom(14).Height(62).AlignLeft().Image(logoBytes).FitHeight();
                    }

                    // Company (left) + Client (right)
                    col.Item().PaddingBottom(18).Row(row =>
                    {
                        row.RelativeItem().Column(left =>
                        {
                            left.Item().Text(company.CompanyName ?? string.Empty).Bold().FontSize(10.5f);
                            if (!string.IsNullOrWhiteSpace(company.VatNumber))
                                left.Item().Text($"P. IVA: {company.VatNumber}");
                            if (!string.IsNullOrWhiteSpace(company.TaxCode))
                                left.Item().Text($"C. F.: {company.TaxCode}");
                            if (!string.IsNullOrWhiteSpace(company.AddressLine1))
                                left.Item().Text(company.AddressLine1);
                            if (!string.IsNullOrWhiteSpace(company.AddressLine2))
                                left.Item().Text(company.AddressLine2);

                            var cityLine = string.Join(" ", new[] { company.City, company.Province, company.PostalCode }.Where(s => !string.IsNullOrWhiteSpace(s)));
                            if (!string.IsNullOrWhiteSpace(cityLine))
                                left.Item().Text(cityLine);
                            left.Item().Text(CountryLabel(company.Country));
                        });

                        row.RelativeItem().AlignRight().Column(right =>
                        {
                            var client = invoice.Client;
                            if (client is not null)
                            {
                                right.Item().AlignRight().Text(client.Name ?? string.Empty).Bold().FontSize(10.5f);
                                if (!string.IsNullOrWhiteSpace(client.VatNumber))
                                    right.Item().AlignRight().Text($"P. IVA: {client.VatNumber}");
                                if (!string.IsNullOrWhiteSpace(client.TaxCode))
                                    right.Item().AlignRight().Text($"C. F.: {client.TaxCode}");
                                if (!string.IsNullOrWhiteSpace(client.AddressLine1))
                                    right.Item().AlignRight().Text(client.AddressLine1);
                                if (!string.IsNullOrWhiteSpace(client.AddressLine2))
                                    right.Item().AlignRight().Text(client.AddressLine2);

                                var cityLine = string.Join(" ", new[] { client.City, client.Province, client.PostalCode }.Where(s => !string.IsNullOrWhiteSpace(s)));
                                if (!string.IsNullOrWhiteSpace(cityLine))
                                    right.Item().AlignRight().Text(cityLine);
                                right.Item().AlignRight().Text(CountryLabel(client.Country));
                            }
                        });
                    });

                    // Invoice metadata (right aligned like reference Fattura_09_26.pdf)
                    col.Item().PaddingBottom(18).AlignRight().Width(220).Column(meta =>
                    {
                        meta.Item().AlignRight().Text($"Fattura: {invoice.InvoiceNumber}").FontSize(10.5f);
                        if (invoice.IsCourtesyCopy)
                        {
                            meta.Item().PaddingTop(4).AlignRight().Text("Copia di cortesia").Bold().FontSize(10.5f);
                        }

                        meta.Item().PaddingTop(8).Table(t =>
                        {
                            t.ColumnsDefinition(c =>
                            {
                                c.RelativeColumn();
                                c.ConstantColumn(85);
                            });

                            if (!string.IsNullOrWhiteSpace(invoice.OrderNumber))
                            {
                                t.Cell().PaddingVertical(2).AlignRight().Text("Numero d'ordine");
                                t.Cell().PaddingVertical(2).AlignRight().Text(invoice.OrderNumber);
                            }

                            t.Cell().PaddingVertical(2).AlignRight().Text("Data fattura:");
                            t.Cell().PaddingVertical(2).AlignRight().Text(issueDateLocal.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture));

                            if (!string.IsNullOrWhiteSpace(invoice.PaymentMethodDescription))
                            {
                                t.Cell().PaddingVertical(2).AlignRight().Text("Pagamento:");
                                t.Cell().PaddingVertical(2).AlignRight().Text(invoice.PaymentMethodDescription);
                            }
                        });
                    });

                    // Line items table
                    col.Item().Table(table =>
                    {
                        table.ColumnsDefinition(columns =>
                        {
                            columns.ConstantColumn(58);  // Articolo
                            columns.RelativeColumn();      // Descrizione
                            columns.ConstantColumn(44);  // Q.tà
                            columns.ConstantColumn(68);  // Prezzo
                            columns.ConstantColumn(72);  // Totale
                        });

                        table.Header(header =>
                        {
                            header.Cell().BorderBottom(1).BorderColor("#475569").PaddingVertical(5).Text("Articolo").Bold();
                            header.Cell().BorderBottom(1).BorderColor("#475569").PaddingVertical(5).Text("Descrizione").Bold();
                            header.Cell().BorderBottom(1).BorderColor("#475569").PaddingVertical(5).AlignRight().Text("Q.tà").Bold();
                            header.Cell().BorderBottom(1).BorderColor("#475569").PaddingVertical(5).AlignRight().Text("Prezzo").Bold();
                            header.Cell().BorderBottom(1).BorderColor("#475569").PaddingVertical(5).AlignRight().Text("Totale").Bold();
                        });

                        var orderedLines = invoice.Lines
                            .OrderBy(l => l.TripDateUtc ?? DateTime.MaxValue)
                            .ThenBy(l => l.SortOrder)
                            .ThenBy(l => l.Id)
                            .ToList();

                        var rowsToRender = invoice.IsCourtesyCopy
                            ? orderedLines.Select(l => (
                                l.ItemName ?? string.Empty,
                                AgendaNormalizer.FormatLineDescriptionForExport(l.TripDateUtc, l.Description, invoice.Client?.TimeZoneId),
                                l.Quantity,
                                l.UnitPrice,
                                l.LineTotal)).ToList()
                            : orderedLines
                                .GroupBy(l => (l.ItemName ?? string.Empty).Trim())
                                .Select(g =>
                                {
                                    var totalQty = g.Sum(x => x.Quantity);
                                    var totalSum = g.Sum(x => x.LineTotal);
                                    var avgPrice = totalQty != 0 ? InvoiceCalculator.Round2(totalSum / totalQty) : 0m;
                                    return (g.Key, string.Empty, totalQty, avgPrice, totalSum);
                                })
                                .ToList();

                        for (var i = 0; i < rowsToRender.Count; i++)
                        {
                            var row = rowsToRender[i];
                            var bg = i % 2 == 0 ? "#F1F5F9" : "#FFFFFF";

                            table.Cell().Background(bg).PaddingVertical(6).PaddingHorizontal(4).Text(row.Item1);
                            table.Cell().Background(bg).PaddingVertical(6).PaddingHorizontal(4).Text(row.Item2);
                            table.Cell().Background(bg).PaddingVertical(6).PaddingHorizontal(4).AlignRight().Text(Num(row.Item3));
                            table.Cell().Background(bg).PaddingVertical(6).PaddingHorizontal(4).AlignRight().Text(Money(row.Item4));
                            table.Cell().Background(bg).PaddingVertical(6).PaddingHorizontal(4).AlignRight().Text(Money(row.Item5));
                        }
                    });

                    // Totals block (ShowEntire prevents orphaned totals split across pages)
                    col.Item().PaddingTop(8).ShowEntire().Table(totals =>
                    {
                        totals.ColumnsDefinition(c =>
                        {
                            c.RelativeColumn();
                            c.ConstantColumn(90);
                        });

                        void AddTotalRow(string label, string value, bool shaded = false, bool bold = false)
                        {
                            var bg = shaded ? "#F1F5F9" : "#FFFFFF";
                            var lCell = totals.Cell().Background(bg).PaddingVertical(5).PaddingHorizontal(6).AlignRight().Text(label);
                            var vCell = totals.Cell().Background(bg).PaddingVertical(5).PaddingHorizontal(6).AlignRight().Text(value);
                            if (bold)
                            {
                                lCell.Bold();
                                vCell.Bold();
                            }
                        }

                        AddTotalRow("Imponibile", Money(invoice.Subtotal), shaded: false);

                        if (invoice.DiscountPercent != 0)
                        {
                            AddTotalRow($"Valore sconto {Num(invoice.DiscountPercent)}%", Money(invoice.DiscountValueCalculated), shaded: true);
                        }

                        if (invoice.DiscountAmount != 0)
                        {
                            AddTotalRow("Sconto fisso", Money(invoice.DiscountAmount), shaded: true);
                        }

                        if (invoice.RoundingEuro != 0)
                        {
                            AddTotalRow("Euro di arrotondamento", Money(invoice.RoundingEuro), shaded: false);
                        }

                        if (invoice.DiscountPercent != 0 || invoice.RoundingEuro != 0 || invoice.DiscountAmount != 0)
                        {
                            AddTotalRow("Imponibile", Money(invoice.DiscountedSubtotal), shaded: false);
                        }

                        if (invoice.SurchargeValue != 0)
                        {
                            var desc = string.IsNullOrWhiteSpace(invoice.SurchargeDescription) ? "Rincaro spese gasolio:" : invoice.SurchargeDescription;
                            AddTotalRow(desc, Money(invoice.SurchargeValue), shaded: true);
                            AddTotalRow("Imponibile", Money(InvoiceCalculator.Round2(invoice.DiscountedSubtotal + invoice.SurchargeValue)), shaded: false);
                        }

                        if (invoice.SurchargePercent != 0)
                        {
                            var desc = string.IsNullOrWhiteSpace(invoice.SurchargeDescription) ? "Rincaro spese gasolio:" : invoice.SurchargeDescription;
                            AddTotalRow($"{desc} ({Num(invoice.SurchargePercent)}%)", Money(invoice.SurchargePercentCalculated), shaded: true);
                            AddTotalRow("Imponibile", Money(invoice.TaxableFinal), shaded: false);
                        }

                        AddTotalRow($"I.V.A. ({Num(invoice.VatRatePercent)}%)", Money(invoice.VatAmount), shaded: true);
                        AddTotalRow("Totale", Money(invoice.TotalAmount), shaded: false, bold: true);
                    });

                    if (!string.IsNullOrWhiteSpace(invoice.Notes))
                    {
                        col.Item().PaddingTop(16).Column(notes =>
                        {
                            notes.Item().Text("Note").Bold();
                            notes.Item().Text(invoice.Notes).FontSize(8.5f).FontColor("#475569");
                        });
                    }
                });

                page.Footer().AlignRight().Text(t =>
                {
                    t.Span("Pagina ").FontSize(8).FontColor("#64748B");
                    t.CurrentPageNumber().FontSize(8).FontColor("#64748B");
                    t.Span(" / ").FontSize(8).FontColor("#64748B");
                    t.TotalPages().FontSize(8).FontColor("#64748B");
                });
            });
        });

        return document.GeneratePdf();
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

    private static string CountryLabel(string? code) => code?.ToUpperInvariant() switch
    {
        "IT" => "Italia",
        "DE" => "Germania",
        "FR" => "Francia",
        "CH" => "Svizzera",
        "AT" => "Austria",
        _ => code ?? "Italia"
    };
}
