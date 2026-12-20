using System.Globalization;
using System.Text.RegularExpressions;
using NexVoce.Domain.Entities;

namespace NexVoce.Domain.Contracts;

public enum SmtpSecurityMode
{
    Auto = 0,
    StartTls = 1,
    SslOnConnect = 2,
    None = 3
}

public class EmailSettings
{
    public bool Enabled { get; set; }
    public string SmtpHost { get; set; } = string.Empty;
    public int SmtpPort { get; set; } = 587;
    public SmtpSecurityMode SecurityMode { get; set; } = SmtpSecurityMode.StartTls;
    public string SmtpUsername { get; set; } = string.Empty;
    public string SmtpPassword { get; set; } = string.Empty;
    public string FromEmail { get; set; } = string.Empty;
    public string FromName { get; set; } = "NexVoce";
    public string? DefaultCc { get; set; }

    public string SubjectTemplate { get; set; } = DefaultSubjectTemplate;
    public string BodyTemplate { get; set; } = DefaultBodyTemplate;

    public const string DefaultSubjectTemplate = "Fattura n. {NumeroFattura} del {DataFattura} — {NomeAzienda}";

    public const string DefaultBodyTemplate = """
        Gentile {NomeCliente},

        in allegato trasmettiamo copia di cortesia della Fattura n. {NumeroFattura} del {DataFattura} (Rif. Ordine: {NumeroOrdine}).

        Riepilogo documento:
        - Imponibile: {Imponibile}
        - IVA: {IVA}
        - Totale: {Totale}

        Cordiali saluti,
        {NomeAzienda}
        """;

    public static readonly string[] AvailablePlaceholders =
    [
        "{NumeroFattura}",
        "{DataFattura}",
        "{DataScadenza}",
        "{NumeroOrdine}",
        "{NomeCliente}",
        "{NomeAzienda}",
        "{Subtotale}",
        "{Imponibile}",
        "{IVA}",
        "{Totale}",
        "{Valuta}"
    ];
}

public record EmailOperationResult(bool Success, string Message);

public record InvoiceEmailAttachment(string FileName, string ContentType, byte[] Content);

public record InvoiceEmailRequest(
    string ToEmail,
    string? CcEmails,
    string Subject,
    string Body,
    IReadOnlyList<InvoiceEmailAttachment> Attachments);

public static class EmailTemplateRenderer
{
    private static readonly CultureInfo ItCulture = new("it-IT");

    public static string Render(string? template, Invoice invoice, CompanyProfile? company)
    {
        if (string.IsNullOrEmpty(template))
            return string.Empty;

        var issueLocal = ToClientLocal(invoice.IssueDateUtc, invoice.Client?.TimeZoneId);
        var dueLocal = invoice.DueDateUtc.HasValue
            ? ToClientLocal(invoice.DueDateUtc.Value, invoice.Client?.TimeZoneId).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)
            : "-";

        var symbol = invoice.CurrencyCode?.ToUpperInvariant() switch
        {
            "USD" => "$",
            "GBP" => "£",
            "CHF" => "CHF ",
            _ => "€"
        };
        string Money(decimal v) => $"{symbol}{v.ToString("N2", ItCulture)}";

        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["NumeroFattura"] = invoice.InvoiceNumber ?? string.Empty,
            ["DataFattura"] = issueLocal.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
            ["DataScadenza"] = dueLocal,
            ["NumeroOrdine"] = string.IsNullOrWhiteSpace(invoice.OrderNumber) ? "-" : invoice.OrderNumber.Trim(),
            ["NomeCliente"] = invoice.Client?.Name ?? string.Empty,
            ["NomeAzienda"] = company?.CompanyName ?? string.Empty,
            ["Subtotale"] = Money(invoice.Subtotal),
            ["Imponibile"] = Money(invoice.TaxableFinal),
            ["IVA"] = Money(invoice.VatAmount),
            ["Totale"] = Money(invoice.TotalAmount),
            ["Valuta"] = invoice.CurrencyCode ?? "EUR"
        };

        return Regex.Replace(template, @"\{([A-Za-z0-9_]+)\}", m =>
        {
            var key = m.Groups[1].Value;
            return map.TryGetValue(key, out var val) ? val : m.Value;
        });
    }

    private static DateTime ToClientLocal(DateTime utc, string? timeZoneId)
    {
        var normalized = utc.Kind == DateTimeKind.Utc ? utc : DateTime.SpecifyKind(utc, DateTimeKind.Utc);
        if (string.IsNullOrWhiteSpace(timeZoneId)) return normalized;
        try
        {
            var tz = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
            return TimeZoneInfo.ConvertTimeFromUtc(normalized, tz);
        }
        catch
        {
            return normalized;
        }
    }
}
