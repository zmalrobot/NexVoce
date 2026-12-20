using System.Globalization;
using ClosedXML.Excel;
using NexVoce.Domain.Entities;
using NexVoce.Domain.Enums;
using NexVoce.Domain.Services;

namespace NexVoce.Infrastructure.Export;

public interface IFlatRateExpenseExcelGenerator
{
    byte[] GenerateXlsx(FlatRateExpenseSummary summary, CompanyProfile company);
}

public class FlatRateExpenseExcelGenerator : IFlatRateExpenseExcelGenerator
{
    private static readonly string[] MonthNames =
    [
        "", "Gennaio", "Febbraio", "Marzo", "Aprile", "Maggio", "Giugno",
        "Luglio", "Agosto", "Settembre", "Ottobre", "Novembre", "Dicembre"
    ];

    public byte[] GenerateXlsx(FlatRateExpenseSummary summary, CompanyProfile company)
    {
        FlatRateExpenseCalculator.Recalculate(summary, inferTierFromProvince: false);

        using var wb = new XLWorkbook();
        wb.Style.Font.FontName = "Arial";
        wb.Style.Font.FontSize = 10;

        var currencyFormat = GetExcelCurrencyFormat(summary.CurrencyCode);
        var clientTz = summary.Client?.TimeZoneId ?? "Europe/Rome";

        var summarySheet = wb.Worksheets.Add("Riepilogo Annuale");
        var monthTotalRows = new Dictionary<int, (int LastDataRow, int TotalRow)>();

        // 1. Create the 12 monthly sheets first so we know exact row indices for cross-sheet formulas
        for (var month = 1; month <= 12; month++)
        {
            var monthName = MonthNames[month];
            var monthLines = summary.Lines
                .Where(l => l.Month == month)
                .OrderBy(l => l.TripDateUtc)
                .ThenBy(l => l.SortOrder)
                .ToList();

            var (lastDataRow, totalRow) = BuildMonthlySheet(
                wb, monthName, month, summary, company, monthLines, clientTz, currencyFormat);
            monthTotalRows[month] = (lastDataRow, totalRow);
        }

        // 2. Populate the Annual Summary sheet with cross-sheet formulas
        BuildAnnualSummarySheet(summarySheet, summary, company, monthTotalRows, currencyFormat);

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    private static void BuildAnnualSummarySheet(
        IXLWorksheet ws,
        FlatRateExpenseSummary summary,
        CompanyProfile company,
        Dictionary<int, (int LastDataRow, int TotalRow)> monthRows,
        string currencyFormat)
    {
        ws.PageSetup.PaperSize = XLPaperSize.A4Paper;
        ws.PageSetup.PageOrientation = XLPageOrientation.Portrait;
        ws.PageSetup.FitToPages(1, 1);

        ws.Column(1).Width = 2;
        ws.Column(2).Width = 24;
        ws.Column(3).Width = 14;
        ws.Column(4).Width = 14;
        ws.Column(5).Width = 20;

        ws.Cell("B2").Value = company.CompanyName ?? string.Empty;
        ws.Cell("B2").Style.Font.Bold = true;
        ws.Cell("B2").Style.Font.FontSize = 12;

        var fiscalParts = new List<string>();
        if (!string.IsNullOrWhiteSpace(company.VatNumber)) fiscalParts.Add($"P.I. {company.VatNumber}");
        if (!string.IsNullOrWhiteSpace(company.TaxCode)) fiscalParts.Add($"C.F. {company.TaxCode}");
        if (!string.IsNullOrWhiteSpace(company.BusinessRegistryNumber)) fiscalParts.Add(company.BusinessRegistryNumber);
        ws.Cell("B3").Value = string.Join(" · ", fiscalParts);
        ws.Cell("B3").Style.Font.FontSize = 9;
        ws.Cell("B3").Style.Font.FontColor = XLColor.FromHtml("#475569");

        ws.Range("B5:E5").Merge();
        ws.Cell("B5").Value = $"Prospetto Annuale della Deduzione Forfettaria — {summary.Year}";
        ws.Cell("B5").Style.Font.Bold = true;
        ws.Cell("B5").Style.Font.FontSize = 15;
        ws.Cell("B5").Style.Font.FontColor = XLColor.FromHtml("#1E293B");

        var metaInfo = $"Cliente: {summary.Client?.Name ?? "-"}";
        if (!string.IsNullOrWhiteSpace(summary.DepartureLocation))
            metaInfo += $" · Partenze da: {summary.DepartureLocation}";
        if (!string.IsNullOrWhiteSpace(summary.VersionLabel))
            metaInfo += $" · Versione: {summary.VersionLabel}";
        ws.Range("B6:E6").Merge();
        ws.Cell("B6").Value = metaInfo;
        ws.Cell("B6").Style.Font.FontSize = 9.5;

        var rateInfo = summary.RateMode == FlatRateRateMode.TwoTierRegional
            ? $"Tariffa 2 fasce: Regioni confinanti {summary.BorderingRegionDailyRate:N2} / Oltre {summary.DailyRate:N2} ({summary.CurrencyCode}/gg)"
            : (summary.DailyRate > 0
                ? $"Tariffa unica: {summary.DailyRate:N2} {summary.CurrencyCode}/gg"
                : "Tariffa giornaliera: non ancora impostata (in attesa decreto MEF)");
        ws.Range("B7:E7").Merge();
        ws.Cell("B7").Value = rateInfo;
        ws.Cell("B7").Style.Font.FontSize = 9;
        ws.Cell("B7").Style.Font.FontColor = XLColor.FromHtml("#475569");

        // Table headers (Row 9)
        var headers = new[] { "Mese", "N° Viaggi", "Giorni (Gg)", "Totale Deduzione" };
        for (var i = 0; i < headers.Length; i++)
        {
            var cell = ws.Cell(9, i + 2);
            cell.Value = headers[i];
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#E2E8F0");
            cell.Style.Alignment.Horizontal = i == 0 ? XLAlignmentHorizontalValues.Left : XLAlignmentHorizontalValues.Right;
            cell.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        }

        // Monthly rows (10..21)
        for (var month = 1; month <= 12; month++)
        {
            var r = 9 + month;
            var sheetName = MonthNames[month];
            var (lastDataRow, totalRow) = monthRows[month];

            ws.Cell(r, 2).Value = sheetName;
            ws.Cell(r, 3).FormulaA1 = $"=COUNT('{sheetName}'!I11:I{lastDataRow})";
            ws.Cell(r, 4).FormulaA1 = $"=SUM('{sheetName}'!I11:I{lastDataRow})";
            ws.Cell(r, 5).FormulaA1 = $"='{sheetName}'!J{totalRow}";

            ws.Cell(r, 3).Style.NumberFormat.Format = "#,##0";
            ws.Cell(r, 4).Style.NumberFormat.Format = "#,##0";
            ws.Cell(r, 5).Style.NumberFormat.Format = currencyFormat;

            for (var c = 2; c <= 5; c++)
            {
                ws.Cell(r, c).Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                ws.Cell(r, c).Style.Alignment.Horizontal = c == 2 ? XLAlignmentHorizontalValues.Left : XLAlignmentHorizontalValues.Right;
            }
        }

        // Grand total (Row 22)
        ws.Cell(22, 2).Value = "TOTALE ANNUALE";
        ws.Cell(22, 3).FormulaA1 = "=SUM(C10:C21)";
        ws.Cell(22, 4).FormulaA1 = "=SUM(D10:D21)";
        ws.Cell(22, 5).FormulaA1 = "=SUM(E10:E21)";

        ws.Cell(22, 3).Style.NumberFormat.Format = "#,##0";
        ws.Cell(22, 4).Style.NumberFormat.Format = "#,##0";
        ws.Cell(22, 5).Style.NumberFormat.Format = currencyFormat;

        for (var c = 2; c <= 5; c++)
        {
            var cell = ws.Cell(22, c);
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#F1F5F9");
            cell.Style.Border.OutsideBorder = XLBorderStyleValues.Medium;
            cell.Style.Alignment.Horizontal = c == 2 ? XLAlignmentHorizontalValues.Left : XLAlignmentHorizontalValues.Right;
        }
    }

    private static (int LastDataRow, int TotalRow) BuildMonthlySheet(
        XLWorkbook wb,
        string monthName,
        int month,
        FlatRateExpenseSummary summary,
        CompanyProfile company,
        List<FlatRateExpenseLine> lines,
        string clientTz,
        string currencyFormat)
    {
        var ws = wb.Worksheets.Add(monthName);
        ws.PageSetup.PaperSize = XLPaperSize.A4Paper;
        ws.PageSetup.PageOrientation = XLPageOrientation.Landscape;
        ws.PageSetup.FitToPages(1, 0);

        // Column widths faithful to Actual/Spese A4 landscape template
        ws.Column("A").Width = 2.0;
        ws.Column("B").Width = 4.5;
        ws.Column("C").Width = 22.0;
        ws.Column("D").Width = 10.5;
        ws.Column("E").Width = 12.0;
        ws.Column("F").Width = 12.0;
        ws.Column("G").Width = 9.5;
        ws.Column("H").Width = 9.5;
        ws.Column("I").Width = 10.0;
        ws.Column("J").Width = 13.0;
        ws.Column("K").Width = 12.0;
        ws.Column("L").Width = 5.0;
        ws.Column("M").Width = 14.0;

        // Company block (B1:B7)
        ws.Cell("B1").Value = company.CompanyName ?? string.Empty;
        ws.Cell("B1").Style.Font.Bold = true;
        ws.Cell("B1").Style.Font.FontSize = 9;

        ws.Cell("B2").Value = company.AddressLine1 ?? string.Empty;
        ws.Cell("B2").Style.Font.FontSize = 8.5;

        var cityLine = string.Join(" ", new[]
        {
            company.PostalCode,
            company.City,
            string.IsNullOrWhiteSpace(company.Province) ? null : $"({company.Province})"
        }.Where(s => !string.IsNullOrWhiteSpace(s)));
        ws.Cell("B3").Value = cityLine;
        ws.Cell("B3").Style.Font.FontSize = 8.5;

        ws.Cell("B4").Value = string.IsNullOrWhiteSpace(company.VatNumber) ? string.Empty : $"P.I.{company.VatNumber}";
        ws.Cell("B4").Style.Font.FontSize = 8.5;

        ws.Cell("B5").Value = string.IsNullOrWhiteSpace(company.TaxCode) ? string.Empty : $"C.F.{company.TaxCode}";
        ws.Cell("B5").Style.Font.FontSize = 8.5;

        if (!string.IsNullOrWhiteSpace(company.BusinessRegistryNumber))
        {
            ws.Cell("B6").Value = company.BusinessRegistryNumber;
            ws.Cell("B6").Style.Font.FontSize = 8.5;
        }

        // Main Title (D2:J3)
        ws.Range("D2:J3").Merge();
        ws.Cell("D2").Value = "Prospetto della deduzione forfettaria";
        ws.Cell("D2").Style.Font.Bold = true;
        ws.Cell("D2").Style.Font.FontSize = 18;
        ws.Cell("D2").Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        ws.Cell("D2").Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;

        // Month & Departure Subtitle (D5:J6)
        ws.Range("D5:J6").Merge();
        var subtitle = string.IsNullOrWhiteSpace(summary.DepartureLocation)
            ? $"{monthName.ToUpperInvariant()} {summary.Year}"
            : $"{monthName.ToUpperInvariant()} {summary.Year}: PARTENZE DA {summary.DepartureLocation.ToUpperInvariant()}";
        ws.Cell("D5").Value = subtitle;
        ws.Cell("D5").Style.Font.FontSize = 14;
        ws.Cell("D5").Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
        ws.Cell("D5").Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;

        // "Estremi documento" header (K9:M9)
        ws.Range("K9:M9").Merge();
        ws.Cell("K9").Value = "Estremi documento";
        ws.Cell("K9").Style.Font.FontSize = 8;
        ws.Cell("K9").Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        ws.Range("K9:M9").Style.Border.OutsideBorder = XLBorderStyleValues.Thin;

        // Table Header Row (Row 10)
        ws.Cell("B10").Value = "";
        ws.Range("C10:F10").Merge();
        ws.Cell("C10").Value = "Destinazione";
        ws.Cell("G10").Value = "Provincia";
        ws.Cell("H10").Value = "Arrivo";
        ws.Cell("I10").Value = "Gg";
        ws.Cell("J10").Value = "Deduzione";
        ws.Cell("K10").Value = "Data";
        ws.Cell("L10").Value = "N°";
        ws.Cell("M10").Value = "DDT";

        var headerRange = ws.Range("B10:M10");
        headerRange.Style.Font.Bold = true;
        headerRange.Style.Font.FontSize = 9.5;
        headerRange.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        headerRange.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        headerRange.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
        headerRange.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;

        // At least 19 rows (11..29) matching the classic template; expand dynamically if >19 trips
        var slotCount = Math.Max(19, lines.Count);
        var lastDataRow = 10 + slotCount;
        var totalRow = lastDataRow + 1;

        for (var i = 0; i < slotCount; i++)
        {
            var r = 11 + i;
            ws.Range(r, 3, r, 6).Merge();

            ws.Cell(r, 2).Value = i + 1;
            ws.Cell(r, 2).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

            if (i < lines.Count)
            {
                var line = lines[i];
                var localDate = FlatRateExpenseCalculator.ConvertUtcToClientLocal(line.TripDateUtc, clientTz);

                ws.Cell(r, 3).Value = line.Destination ?? string.Empty;
                ws.Cell(r, 3).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;

                ws.Cell(r, 7).Value = line.Province ?? string.Empty;
                ws.Cell(r, 7).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

                ws.Cell(r, 8).Value = line.ArrivalNote ?? string.Empty;
                ws.Cell(r, 8).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

                ws.Cell(r, 9).Value = line.Days;
                ws.Cell(r, 9).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

                if (line.DeductionAmount > 0m || line.DailyRateApplied > 0m)
                {
                    ws.Cell(r, 10).Value = line.DeductionAmount;
                    ws.Cell(r, 10).Style.NumberFormat.Format = currencyFormat;
                }
                ws.Cell(r, 10).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

                ws.Cell(r, 11).Value = localDate.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);
                ws.Cell(r, 11).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

                ws.Cell(r, 12).Value = "N°";
                ws.Cell(r, 12).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

                ws.Cell(r, 13).Value = line.DeliveryNoteNumber ?? string.Empty;
                ws.Cell(r, 13).Style.NumberFormat.Format = "@";
                ws.Cell(r, 13).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            }

            var rowRange = ws.Range(r, 2, r, 13);
            rowRange.Style.Font.FontSize = 9.5;
            rowRange.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
            rowRange.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        }

        // Footer Total Row
        ws.Range(totalRow, 3, totalRow, 6).Merge();
        ws.Cell(totalRow, 3).Value = "TOTALE =";
        ws.Cell(totalRow, 3).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

        ws.Cell(totalRow, 9).FormulaA1 = $"=SUM(I11:I{lastDataRow})";
        ws.Cell(totalRow, 9).Style.NumberFormat.Format = "#,##0";
        ws.Cell(totalRow, 9).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

        ws.Cell(totalRow, 10).FormulaA1 = $"=SUM(J11:J{lastDataRow})";
        ws.Cell(totalRow, 10).Style.NumberFormat.Format = currencyFormat;
        ws.Cell(totalRow, 10).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

        var totalRange = ws.Range(totalRow, 2, totalRow, 13);
        totalRange.Style.Font.Bold = true;
        totalRange.Style.Font.FontSize = 10;
        totalRange.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
        totalRange.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;

        return (lastDataRow, totalRow);
    }

    private static string GetExcelCurrencyFormat(string? currencyCode) =>
        (currencyCode ?? "EUR").ToUpperInvariant() switch
        {
            "USD" => "$#,##0.00",
            "GBP" => "£#,##0.00",
            "CHF" => "\"CHF \"#,##0.00",
            _ => "€ #,##0.00"
        };
}
