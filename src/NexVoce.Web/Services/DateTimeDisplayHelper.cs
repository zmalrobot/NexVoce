using System.Globalization;

namespace NexVoce.Web.Services;

public static class DateTimeDisplayHelper
{
    public static DateTime ConvertUtcToClientTime(DateTime utcDateTime, string? timeZoneId)
    {
        var utc = DateTime.SpecifyKind(utcDateTime, DateTimeKind.Utc);
        if (string.IsNullOrWhiteSpace(timeZoneId))
            timeZoneId = "Europe/Rome";

        try
        {
            var tz = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
            return TimeZoneInfo.ConvertTimeFromUtc(utc, tz);
        }
        catch
        {
            return utc;
        }
    }

    public static DateTime ConvertClientDateToUtcMidday(DateTime localDate, string? timeZoneId)
    {
        var middayLocal = DateTime.SpecifyKind(localDate.Date.AddHours(12), DateTimeKind.Unspecified);
        if (string.IsNullOrWhiteSpace(timeZoneId))
            timeZoneId = "Europe/Rome";

        try
        {
            var tz = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
            return TimeZoneInfo.ConvertTimeToUtc(middayLocal, tz);
        }
        catch
        {
            return DateTime.SpecifyKind(middayLocal, DateTimeKind.Utc);
        }
    }

    public static string FormatClientDate(DateTime utcDateTime, string? timeZoneId) =>
        ConvertUtcToClientTime(utcDateTime, timeZoneId).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    public static string FormatClientDateTime(DateTime utcDateTime, string? timeZoneId) =>
        ConvertUtcToClientTime(utcDateTime, timeZoneId).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);

    public static string FormatCurrency(decimal amount, string? currencyCode = "EUR")
    {
        var symbol = currencyCode?.ToUpperInvariant() switch
        {
            "USD" => "$",
            "GBP" => "£",
            "CHF" => "CHF ",
            _ => "€"
        };
        var itCulture = CultureInfo.GetCultureInfo("it-IT");
        return $"{symbol}{amount.ToString("N2", itCulture)}";
    }
}
