using System.Text.RegularExpressions;
using NexVoce.Domain.Entities;
using NexVoce.Domain.Enums;

namespace NexVoce.Domain.Services;

public static partial class FlatRateExpenseCalculator
{
    // Veneto + bordering regions (Trentino-AA, Friuli-VG, Lombardia, Emilia-Romagna)
    private static readonly HashSet<string> BorderingProvinces = new(StringComparer.OrdinalIgnoreCase)
    {
        // Veneto
        "BL", "PD", "RO", "TV", "VE", "VI", "VR",
        // Trentino-Alto Adige
        "BZ", "TN",
        // Friuli-Venezia Giulia
        "GO", "PN", "TS", "UD",
        // Lombardia
        "BG", "BS", "CO", "CR", "LC", "LO", "MB", "MI", "MN", "PV", "SO", "VA",
        // Emilia-Romagna
        "BO", "FC", "FE", "MO", "PC", "PR", "RA", "RE", "RN"
    };

    private static readonly Dictionary<string, string> KnownDestinationProvinces = new(StringComparer.OrdinalIgnoreCase)
    {
        // Abruzzo & Molise
        ["L'Aquila"] = "AQ", ["Aquila"] = "AQ", ["Sulmona"] = "AQ", ["Avezzano"] = "AQ", ["Castel di Sangro"] = "AQ", ["Bazzano"] = "AQ",
        ["Pescara"] = "PE", ["Montesilvano"] = "PE", ["Spoltore"] = "PE", ["Città Sant'Angelo"] = "PE",
        ["Teramo"] = "TE", ["Giulianova"] = "TE", ["Roseto"] = "TE", ["Roseto degli Abruzzi"] = "TE", ["Martinsicuro"] = "TE", ["Ancarano"] = "TE",
        ["Chieti"] = "CH", ["Chieti Scalo"] = "CH", ["Lanciano"] = "CH", ["Vasto"] = "CH", ["Ortona"] = "CH",
        ["Campobasso"] = "CB", ["Termoli"] = "CB", ["Santa Croce di Magliano"] = "CB",
        ["Isernia"] = "IS",
        // Marche & Umbria & Lazio
        ["Ancona"] = "AN", ["Jesi"] = "AN", ["Senigallia"] = "AN", ["Fabriano"] = "AN", ["Osimo"] = "AN",
        ["Ascoli Piceno"] = "AP", ["San Benedetto del Tronto"] = "AP", ["Grottammare"] = "AP", ["Monteprandone"] = "AP",
        ["Macerata"] = "MC", ["Civitanova Marche"] = "MC", ["Civitanova"] = "MC", ["Tolentino"] = "MC", ["Piediripa"] = "MC",
        ["Fermo"] = "FM", ["Porto Sant'Elpidio"] = "FM",
        ["Pesaro"] = "PU", ["Fano"] = "PU", ["Urbino"] = "PU",
        ["Perugia"] = "PG", ["Gubbio"] = "PG", ["Foligno"] = "PG", ["Terni"] = "TR",
        ["Roma"] = "RM", ["Frosinone"] = "FR", ["Latina"] = "LT", ["Rieti"] = "RI", ["Viterbo"] = "VT",
        // Emilia-Romagna & Veneto & Nord
        ["Bologna"] = "BO", ["Ferrara"] = "FE", ["Modena"] = "MO", ["Parma"] = "PR", ["Piacenza"] = "PC",
        ["Ravenna"] = "RA", ["Reggio Emilia"] = "RE", ["Rimini"] = "RN", ["Forlì"] = "FC", ["Cesena"] = "FC",
        ["Belluno"] = "BL", ["Padova"] = "PD", ["Rovigo"] = "RO", ["Treviso"] = "TV", ["Venezia"] = "VE", ["Verona"] = "VR", ["Vicenza"] = "VI",
        ["Trento"] = "TN", ["Bolzano"] = "BZ", ["Udine"] = "UD", ["Trieste"] = "TS", ["Pordenone"] = "PN", ["Gorizia"] = "GO",
        ["Milano"] = "MI", ["Brescia"] = "BS", ["Bergamo"] = "BG", ["Mantova"] = "MN", ["Cremona"] = "CR",
        ["Torino"] = "TO", ["Genova"] = "GE", ["Firenze"] = "FI", ["Livorno"] = "LI", ["Pisa"] = "PI", ["Arezzo"] = "AR", ["Siena"] = "SI",
        // Sud
        ["Napoli"] = "NA", ["Salerno"] = "SA", ["Caserta"] = "CE", ["Benevento"] = "BN", ["Avellino"] = "AV",
        ["Bari"] = "BA", ["Foggia"] = "FG", ["Lecce"] = "LE", ["Taranto"] = "TA", ["Brindisi"] = "BR",
        ["Potenza"] = "PZ", ["Matera"] = "MT", ["Cosenza"] = "CS", ["Catanzaro"] = "CZ", ["Reggio Calabria"] = "RC"
    };

    public static string NormalizeProvinceForDestination(string? destination, string? aiProvince)
    {
        if (!string.IsNullOrWhiteSpace(destination) &&
            KnownDestinationProvinces.TryGetValue(destination.Trim(), out var known))
        {
            return known;
        }

        if (string.IsNullOrWhiteSpace(aiProvince))
            return string.Empty;

        var p = aiProvince.Trim().ToUpperInvariant();
        return p.Length > 2 ? p[..2] : p;
    }

    public static FlatRateZoneTier InferZoneTierFromProvince(string? province)
    {
        if (string.IsNullOrWhiteSpace(province))
            return FlatRateZoneTier.Standard;

        var code = province.Trim().ToUpperInvariant();
        if (code.Length > 2)
            code = code[..2];

        return BorderingProvinces.Contains(code)
            ? FlatRateZoneTier.BorderingRegion
            : FlatRateZoneTier.Standard;
    }

    public static void Recalculate(FlatRateExpenseSummary summary, bool inferTierFromProvince = false)
    {
        if (summary.Lines is null)
            summary.Lines = [];

        foreach (var line in summary.Lines)
        {
            if (line.Days < 1)
                line.Days = 1;

            line.Province = (line.Province ?? string.Empty).Trim().ToUpperInvariant();
            if (line.Province.Length > 4)
                line.Province = line.Province[..4];

            if (inferTierFromProvince && summary.RateMode == FlatRateRateMode.TwoTierRegional)
            {
                line.ZoneTier = InferZoneTierFromProvince(line.Province);
            }

            line.DailyRateApplied = summary.RateMode == FlatRateRateMode.TwoTierRegional &&
                                    line.ZoneTier == FlatRateZoneTier.BorderingRegion
                ? Math.Max(0m, summary.BorderingRegionDailyRate)
                : Math.Max(0m, summary.DailyRate);

            line.DeductionAmount = Math.Round(line.Days * line.DailyRateApplied, 2, MidpointRounding.AwayFromZero);
        }

        // Order lines chronologically within each month and reassign SortOrder
        var ordered = summary.Lines
            .OrderBy(l => l.Month)
            .ThenBy(l => l.TripDateUtc)
            .ThenBy(l => l.SortOrder)
            .ThenBy(l => l.Id)
            .ToList();

        for (var i = 0; i < ordered.Count; i++)
        {
            ordered[i].SortOrder = i + 1;
        }

        summary.Lines = ordered;
        summary.TotalTrips = ordered.Count;
        summary.TotalDays = ordered.Sum(l => l.Days);
        summary.TotalDeduction = Math.Round(ordered.Sum(l => l.DeductionAmount), 2, MidpointRounding.AwayFromZero);
    }

    public static string ExtractFirstDeliveryNoteNumber(string? deliveryNotesExpanded, string? deliveryNotesRaw, string? description)
    {
        foreach (var candidate in new[] { deliveryNotesExpanded, deliveryNotesRaw, description })
        {
            if (string.IsNullOrWhiteSpace(candidate))
                continue;

            var match = DdtNumberRegex().Match(candidate);
            if (match.Success)
                return match.Value;
        }

        return string.Empty;
    }

    public static string ExtractRawRoute(string? routeText, string? description)
    {
        if (!string.IsNullOrWhiteSpace(routeText))
            return routeText.Trim();

        if (string.IsNullOrWhiteSpace(description))
            return string.Empty;

        var lines = description.Replace("\r\n", "\n")
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        // Skip leading date line and B.N. line
        foreach (var l in lines)
        {
            if (AgendaNormalizer.TryExtractLeadingDate(l, out _, out _))
                continue;
            if (l.StartsWith("B.N", StringComparison.OrdinalIgnoreCase))
                continue;
            return l;
        }

        return lines.LastOrDefault() ?? string.Empty;
    }

    public static string ExtractFallbackDestination(string? rawRoute)
    {
        if (string.IsNullOrWhiteSpace(rawRoute))
            return string.Empty;

        var cleaned = rawRoute.Trim();
        var dashIdx = cleaned.IndexOf(" - ", StringComparison.Ordinal);
        if (dashIdx >= 0 && dashIdx + 3 < cleaned.Length)
        {
            cleaned = cleaned[(dashIdx + 3)..].Trim();
        }
        else if (cleaned.EndsWith(" -", StringComparison.Ordinal) || cleaned.EndsWith(" –", StringComparison.Ordinal))
        {
            // Origin prefix with no destination written after the dash
            return string.Empty;
        }

        var stops = cleaned.Split(['+', ',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var lastStop = stops.LastOrDefault() ?? cleaned;

        // Strip trailing delivery count annotations like "(2 SC)"
        lastStop = TrailingAnnotationRegex().Replace(lastStop, string.Empty).Trim();
        return lastStop;
    }

    public static DateTime ConvertUtcToClientLocal(DateTime utcDate, string? clientTimeZoneId)
    {
        var utc = utcDate.Kind == DateTimeKind.Utc ? utcDate : DateTime.SpecifyKind(utcDate, DateTimeKind.Utc);
        try
        {
            var tz = string.IsNullOrWhiteSpace(clientTimeZoneId)
                ? TimeZoneInfo.Utc
                : TimeZoneInfo.FindSystemTimeZoneById(clientTimeZoneId);
            return TimeZoneInfo.ConvertTimeFromUtc(utc, tz);
        }
        catch
        {
            return utc;
        }
    }

    [GeneratedRegex(@"\d{6,12}")]
    private static partial Regex DdtNumberRegex();

    [GeneratedRegex(@"\s*\(\s*\d+\s*(?:SC|CONS|CNS)\.?\s*\)\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex TrailingAnnotationRegex();
}
