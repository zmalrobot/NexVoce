using System.Globalization;
using NexVoce.Domain.Entities;
using NexVoce.Domain.Enums;
using NexVoce.Domain.Services;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace NexVoce.Infrastructure.Export;

public interface IFlatRateExpensePdfGenerator
{
    byte[] GeneratePdf(FlatRateExpenseSummary summary, CompanyProfile company);
}

public class FlatRateExpensePdfGenerator : IFlatRateExpensePdfGenerator
{
    private static readonly CultureInfo ItCulture = CultureInfo.GetCultureInfo("it-IT");

    private static readonly string[] MonthNames =
    [
        "", "Gennaio", "Febbraio", "Marzo", "Aprile", "Maggio", "Giugno",
        "Luglio", "Agosto", "Settembre", "Ottobre", "Novembre", "Dicembre"
    ];

    static FlatRateExpensePdfGenerator()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    public byte[] GeneratePdf(FlatRateExpenseSummary summary, CompanyProfile company)
    {
        FlatRateExpenseCalculator.Recalculate(summary, inferTierFromProvince: false);

        var currencySymbol = (summary.CurrencyCode ?? "EUR").ToUpperInvariant() switch
        {
            "USD" => "$",
            "GBP" => "£",
            "CHF" => "CHF ",
            _ => "€"
        };

        string Money(decimal v) => $"{currencySymbol}{v.ToString("N2", ItCulture)}";

        var clientTz = summary.Client?.TimeZoneId ?? "Europe/Rome";
        var createdLocal = FlatRateExpenseCalculator.ConvertUtcToClientLocal(summary.CreatedAtUtc, clientTz);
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
                    // Logo row (same visual identity as InvoicePdfGenerator)
                    if (logoBytes is not null)
                    {
                        col.Item().PaddingBottom(12).Height(62).AlignLeft().Image(logoBytes).FitHeight();
                    }

                    // Company (left) + Client (right)
                    col.Item().PaddingBottom(16).Row(row =>
                    {
                        row.RelativeItem().Column(left =>
                        {
                            left.Item().Text(company.CompanyName ?? string.Empty).Bold().FontSize(10.5f);
                            if (!string.IsNullOrWhiteSpace(company.VatNumber))
                                left.Item().Text($"P. IVA: {company.VatNumber}");
                            if (!string.IsNullOrWhiteSpace(company.TaxCode))
                                left.Item().Text($"C. F.: {company.TaxCode}");
                            if (!string.IsNullOrWhiteSpace(company.BusinessRegistryNumber))
                                left.Item().Text(company.BusinessRegistryNumber);
                            if (!string.IsNullOrWhiteSpace(company.AddressLine1))
                                left.Item().Text(company.AddressLine1);

                            var cityLine = string.Join(" ", new[] { company.PostalCode, company.City, company.Province }.Where(s => !string.IsNullOrWhiteSpace(s)));
                            if (!string.IsNullOrWhiteSpace(cityLine))
                                left.Item().Text(cityLine);
                        });

                        row.RelativeItem().AlignRight().Column(right =>
                        {
                            var client = summary.Client;
                            if (client is not null)
                            {
                                right.Item().AlignRight().Text(client.Name ?? string.Empty).Bold().FontSize(10.5f);
                                if (!string.IsNullOrWhiteSpace(client.VatNumber))
                                    right.Item().AlignRight().Text($"P. IVA: {client.VatNumber}");
                                if (!string.IsNullOrWhiteSpace(client.AddressLine1))
                                    right.Item().AlignRight().Text(client.AddressLine1);

                                var cityLine = string.Join(" ", new[] { client.PostalCode, client.City, client.Province }.Where(s => !string.IsNullOrWhiteSpace(s)));
                                if (!string.IsNullOrWhiteSpace(cityLine))
                                    right.Item().AlignRight().Text(cityLine);
                            }
                        });
                    });

                    // Document Title & Metadata Box
                    col.Item().PaddingBottom(14).Background("#F1F5F9").Padding(10).Row(row =>
                    {
                        row.RelativeItem().Column(left =>
                        {
                            left.Item().Text($"Prospetto Annuale Spese Forfettarie — {summary.Year}")
                                .Bold().FontSize(12.5f).FontColor("#1E293B");

                            var subParts = new List<string>();
                            if (!string.IsNullOrWhiteSpace(summary.DepartureLocation))
                                subParts.Add($"Partenze da: {summary.DepartureLocation}");
                            if (!string.IsNullOrWhiteSpace(summary.VersionLabel))
                                subParts.Add($"Versione: {summary.VersionLabel}");
                            if (summary.IncludeDraftInvoices)
                                subParts.Add("Include bozze");

                            if (subParts.Count > 0)
                                left.Item().PaddingTop(2).Text(string.Join(" · ", subParts)).FontSize(8.5f).FontColor("#475569");
                        });

                        row.ConstantItem(175).AlignRight().Column(right =>
                        {
                            right.Item().AlignRight().Text($"Generato il: {createdLocal:dd/MM/yyyy}").FontSize(8.5f).FontColor("#475569");
                            var rateLabel = summary.RateMode == FlatRateRateMode.TwoTierRegional
                                ? $"Tariffa 2 fasce: {Money(summary.BorderingRegionDailyRate)} / {Money(summary.DailyRate)}"
                                : (summary.DailyRate > 0 ? $"Tariffa: {Money(summary.DailyRate)}/gg" : "Tariffa: non impostata");
                            right.Item().AlignRight().Text(rateLabel).FontSize(8.5f).Bold();
                        });
                    });

                    // Section 1: Annual Summary Table (12 months)
                    col.Item().PaddingBottom(6).Text("Riepilogo Annuale per Mese").Bold().FontSize(10.5f);
                    col.Item().PaddingBottom(16).Table(table =>
                    {
                        table.ColumnsDefinition(columns =>
                        {
                            columns.RelativeColumn(2);
                            columns.ConstantColumn(65);
                            columns.ConstantColumn(75);
                            columns.ConstantColumn(95);
                        });

                        table.Header(header =>
                        {
                            header.Cell().BorderBottom(1).BorderColor("#475569").PaddingVertical(5).Text("Mese").Bold();
                            header.Cell().BorderBottom(1).BorderColor("#475569").PaddingVertical(5).AlignRight().Text("Viaggi").Bold();
                            header.Cell().BorderBottom(1).BorderColor("#475569").PaddingVertical(5).AlignRight().Text("Giorni (Gg)").Bold();
                            header.Cell().BorderBottom(1).BorderColor("#475569").PaddingVertical(5).AlignRight().Text("Deduzione").Bold();
                        });

                        for (var m = 1; m <= 12; m++)
                        {
                            var mLines = summary.Lines.Where(l => l.Month == m).ToList();
                            var bg = m % 2 == 0 ? "#F1F5F9" : "#FFFFFF";
                            var mTrips = mLines.Count;
                            var mDays = mLines.Sum(l => l.Days);
                            var mDed = mLines.Sum(l => l.DeductionAmount);

                            table.Cell().Background(bg).PaddingVertical(4).PaddingHorizontal(4).Text(MonthNames[m]);
                            table.Cell().Background(bg).PaddingVertical(4).PaddingHorizontal(4).AlignRight().Text(mTrips.ToString(ItCulture));
                            table.Cell().Background(bg).PaddingVertical(4).PaddingHorizontal(4).AlignRight().Text(mDays.ToString(ItCulture));
                            table.Cell().Background(bg).PaddingVertical(4).PaddingHorizontal(4).AlignRight().Text(Money(mDed));
                        }

                        // Annual Grand Total
                        table.Cell().BorderTop(1.2f).BorderColor("#475569").Background("#E2E8F0").PaddingVertical(6).PaddingHorizontal(4).Text("TOTALE ANNUALE").Bold();
                        table.Cell().BorderTop(1.2f).BorderColor("#475569").Background("#E2E8F0").PaddingVertical(6).PaddingHorizontal(4).AlignRight().Text(summary.TotalTrips.ToString(ItCulture)).Bold();
                        table.Cell().BorderTop(1.2f).BorderColor("#475569").Background("#E2E8F0").PaddingVertical(6).PaddingHorizontal(4).AlignRight().Text(summary.TotalDays.ToString(ItCulture)).Bold();
                        table.Cell().BorderTop(1.2f).BorderColor("#475569").Background("#E2E8F0").PaddingVertical(6).PaddingHorizontal(4).AlignRight().Text(Money(summary.TotalDeduction)).Bold();
                    });

                    // Section 2: Monthly Detail Tables
                    var populatedMonths = summary.Lines
                        .GroupBy(l => l.Month)
                        .OrderBy(g => g.Key)
                        .ToList();

                    if (populatedMonths.Count == 0)
                    {
                        col.Item().PaddingTop(8).Text("Nessun viaggio registrato in questo prospetto.")
                            .Italic().FontColor("#64748B");
                    }
                    else
                    {
                        col.Item().PaddingBottom(6).Text("Dettaglio Viaggi per Mese").Bold().FontSize(10.5f);

                        foreach (var group in populatedMonths)
                        {
                            var monthName = group.Key is >= 1 and <= 12 ? MonthNames[group.Key] : group.Key.ToString(CultureInfo.InvariantCulture);
                            var monthLines = group.OrderBy(l => l.TripDateUtc).ThenBy(l => l.SortOrder).ToList();

                            col.Item().PaddingTop(10).PaddingBottom(4).Row(r =>
                            {
                                r.RelativeItem().Text($"{monthName} {summary.Year}").Bold().FontSize(10).FontColor("#1E293B");
                                r.ConstantItem(180).AlignRight().Text($"{monthLines.Count} viaggi · {monthLines.Sum(x => x.Days)} gg · {Money(monthLines.Sum(x => x.DeductionAmount))}")
                                    .FontSize(8.5f).FontColor("#475569");
                            });

                            col.Item().Table(table =>
                            {
                                table.ColumnsDefinition(columns =>
                                {
                                    columns.ConstantColumn(22);  // #
                                    columns.ConstantColumn(58);  // Data
                                    columns.RelativeColumn();    // Destinazione
                                    columns.ConstantColumn(34);  // Prov.
                                    columns.ConstantColumn(28);  // Gg
                                    columns.ConstantColumn(68);  // Deduzione
                                    columns.ConstantColumn(74);  // N° DDT
                                });

                                table.Header(header =>
                                {
                                    header.Cell().BorderBottom(1).BorderColor("#475569").PaddingVertical(4).Text("#").Bold();
                                    header.Cell().BorderBottom(1).BorderColor("#475569").PaddingVertical(4).Text("Data").Bold();
                                    header.Cell().BorderBottom(1).BorderColor("#475569").PaddingVertical(4).Text("Destinazione").Bold();
                                    header.Cell().BorderBottom(1).BorderColor("#475569").PaddingVertical(4).AlignCenter().Text("Prov.").Bold();
                                    header.Cell().BorderBottom(1).BorderColor("#475569").PaddingVertical(4).AlignCenter().Text("Gg").Bold();
                                    header.Cell().BorderBottom(1).BorderColor("#475569").PaddingVertical(4).AlignRight().Text("Deduzione").Bold();
                                    header.Cell().BorderBottom(1).BorderColor("#475569").PaddingVertical(4).AlignRight().Text("N° DDT").Bold();
                                });

                                var idx = 0;
                                foreach (var line in monthLines)
                                {
                                    idx++;
                                    var bg = idx % 2 == 0 ? "#F1F5F9" : "#FFFFFF";
                                    var localDate = FlatRateExpenseCalculator.ConvertUtcToClientLocal(line.TripDateUtc, clientTz);

                                    table.Cell().Background(bg).PaddingVertical(3.5f).PaddingHorizontal(2).Text(idx.ToString(ItCulture)).FontSize(8.5f);
                                    table.Cell().Background(bg).PaddingVertical(3.5f).PaddingHorizontal(2).Text(localDate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)).FontSize(8.5f);
                                    table.Cell().Background(bg).PaddingVertical(3.5f).PaddingHorizontal(2).Text(line.Destination ?? string.Empty).FontSize(8.5f);
                                    table.Cell().Background(bg).PaddingVertical(3.5f).PaddingHorizontal(2).AlignCenter().Text(line.Province ?? string.Empty).FontSize(8.5f);
                                    table.Cell().Background(bg).PaddingVertical(3.5f).PaddingHorizontal(2).AlignCenter().Text(line.Days.ToString(ItCulture)).FontSize(8.5f);
                                    table.Cell().Background(bg).PaddingVertical(3.5f).PaddingHorizontal(2).AlignRight()
                                        .Text(line.DeductionAmount > 0m || line.DailyRateApplied > 0m ? Money(line.DeductionAmount) : "-")
                                        .FontSize(8.5f);
                                    table.Cell().Background(bg).PaddingVertical(3.5f).PaddingHorizontal(2).AlignRight().Text(line.DeliveryNoteNumber ?? string.Empty).FontSize(8.5f);
                                }
                            });
                        }
                    }

                    if (!string.IsNullOrWhiteSpace(summary.Notes))
                    {
                        col.Item().PaddingTop(16).BorderLeft(2).BorderColor("#475569").PaddingLeft(8).Column(n =>
                        {
                            n.Item().Text("Note:").Bold().FontSize(8.5f);
                            n.Item().Text(summary.Notes).FontSize(8.5f).FontColor("#475569");
                        });
                    }
                });

                page.Footer().AlignCenter().Text(text =>
                {
                    text.Span("Pagina ").FontSize(8).FontColor("#64748B");
                    text.CurrentPageNumber().FontSize(8).FontColor("#64748B");
                    text.Span(" / ").FontSize(8).FontColor("#64748B");
                    text.TotalPages().FontSize(8).FontColor("#64748B");
                });
            });
        });

        return document.GeneratePdf();
    }
}
