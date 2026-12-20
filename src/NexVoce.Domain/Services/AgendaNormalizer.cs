using System.Globalization;
using System.Text.RegularExpressions;

namespace NexVoce.Domain.Services;

public static partial class AgendaNormalizer
{
    private const string DefaultOriginPrefix = "Partenza - ";

    private static readonly (Regex Pattern, string Replacement)[] ToponymCorrections =
    [
        (new Regex(@"\bROST?ETO\b|\bROSSETO\b", RegexOptions.IgnoreCase | RegexOptions.Compiled), "Roseto"),
        (new Regex(@"\b(?:GIUGLIANOVA|OTUGGIANOVA)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled), "Giulianova"),
        (new Regex(@"\bMAERTINSICURO\b", RegexOptions.IgnoreCase | RegexOptions.Compiled), "Martinsicuro"),
        (new Regex(@"\bMARTIN\s+SICURO\b", RegexOptions.IgnoreCase | RegexOptions.Compiled), "Martinsicuro"),
        (new Regex(@"\bACQUILA\b", RegexOptions.IgnoreCase | RegexOptions.Compiled), "L'Aquila"),
        (new Regex(@"\b(?:MONTE\s+SILVANO|MATEESILVANO)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled), "Montesilvano"),
        (new Regex(@"\b(?:PIEDILIPA|PREDICIPA)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled), "Piediripa"),
        (new Regex(@"\bNICERATA\b", RegexOptions.IgnoreCase | RegexOptions.Compiled), "Macerata"),
        (new Regex(@"\bCITTA['`]?\s+SANT['`]?\s*ANGELO\b", RegexOptions.IgnoreCase | RegexOptions.Compiled), "Città Sant'Angelo"),
        (new Regex(@"\bS\.?\s*BENEDETTO\b", RegexOptions.IgnoreCase | RegexOptions.Compiled), "San Benedetto del Tronto"),
    ];

    /// <summary>
    /// Expands compact B.N. range strings such as:
    ///   "B.N° 812624662 AL 674" -> "B.N.812624662/63/64/65/66/67/68/69/70/71/72/73/74"
    ///   "812627003 AL 013" -> "B.N.812627003/04/05/06/07/08/09/10/11/12/13"
    ///   "812624662 AL 665 - 812614344" -> "B.N.812624662/63/64/65-812614344"
    /// </summary>
    public static string ExpandDeliveryNotes(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return string.Empty;

        var cleaned = raw.Trim();
        // Already expanded? Normalize prefix only
        if (cleaned.Contains('/') && !Regex.IsMatch(cleaned, @"\bAL\b", RegexOptions.IgnoreCase))
        {
            return EnsureBnPrefix(cleaned);
        }

        // Capture primary range: optional prefix, start number (6-12 digits), "AL", end suffix (1-9 digits), optional extras
        var rangeMatch = RangeRegex().Match(cleaned);
        if (!rangeMatch.Success)
        {
            return EnsureBnPrefix(cleaned);
        }

        var startStr = rangeMatch.Groups["start"].Value;
        var endSuffixStr = rangeMatch.Groups["end"].Value;
        var remainder = cleaned[(rangeMatch.Index + rangeMatch.Length)..].Trim();

        if (!long.TryParse(startStr, CultureInfo.InvariantCulture, out var startNum) ||
            !long.TryParse(endSuffixStr, CultureInfo.InvariantCulture, out var endSuffix))
        {
            return EnsureBnPrefix(cleaned);
        }

        long endNum;
        if (endSuffixStr.Length >= startStr.Length)
        {
            endNum = endSuffix;
        }
        else
        {
            var modulus = (long)Math.Pow(10, endSuffixStr.Length);
            var startTail = startNum % modulus;
            var basePart = startNum - startTail;
            endNum = basePart + endSuffix;

            // Handle rollover across decade/hundred/thousand boundary (e.g. 995 AL 003 -> 1003, 7003 AL 013 -> 7013)
            if (endNum < startNum)
            {
                endNum += modulus;
            }
        }

        // Guard against absurd ranges caused by OCR misread (> 200 documents in a single trip)
        if (endNum < startNum || (endNum - startNum) > 200)
        {
            return EnsureBnPrefix(cleaned);
        }

        var parts = new List<string> { startStr };
        for (var current = startNum + 1; current <= endNum; current++)
        {
            var suffix = (current % 100).ToString("D2", CultureInfo.InvariantCulture);
            parts.Add(suffix);
        }

        var expanded = "B.N." + string.Join('/', parts);

        // Append any extra out-of-sequence bolle (e.g., "-812614344" or "+ 812614344")
        if (!string.IsNullOrWhiteSpace(remainder))
        {
            var extraNumbers = ExtraNumberRegex().Matches(remainder)
                .Select(m => m.Value)
                .ToList();
            if (extraNumbers.Count > 0)
            {
                expanded += "-" + string.Join("-", extraNumbers);
            }
        }

        return expanded;
    }

    /// <summary>
    /// Normalizes route strings:
    /// - Ensures "Partenza - " prefix
    /// - Converts "2 CNS", "2 CONS", "(2 CONS)", "(2 CNS)" -> "(2 SC)"
    /// - Applies known handwritten toponym corrections
    /// - Joins stops with "+"
    /// </summary>
    public static string NormalizeRoute(string? rawRoute)
    {
        if (string.IsNullOrWhiteSpace(rawRoute))
            return string.Empty;

        var text = rawRoute.Trim();

        // Strip existing origin prefix if present so we normalize cleanly
        text = OriginPrefixRegex().Replace(text, string.Empty).Trim();

        // Normalize multiple delivery annotations: (2 CONS), 2 CONS, 2 CNS, (2 SC), 2 sc -> " (2 SC)"
        text = MultiStopRegex().Replace(text, m => $" ({m.Groups["num"].Value} SC)");

        // Normalize separators (comma, semicolon, newline, " + ") to "+"
        text = Regex.Replace(text, @"\s*[\+\r\n;,]+\s*", "+");
        text = Regex.Replace(text, @"\+{2,}", "+").Trim('+');

        // Apply toponym corrections
        foreach (var (pattern, replacement) in ToponymCorrections)
        {
            text = pattern.Replace(text, replacement);
        }

        // Collapse multiple spaces and clean spaces right after "+"
        text = Regex.Replace(text, @"\s{2,}", " ");
        text = Regex.Replace(text, @"\+\s+", "+").Trim();

        return string.IsNullOrWhiteSpace(text) ? string.Empty : DefaultOriginPrefix + text;
    }

    public static string BuildTripDescription(DateOnly tripDate, string? rawDeliveryNotes, string? rawRoute)
    {
        var dateLine = tripDate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        var body = BuildTripBodyDescription(rawDeliveryNotes, rawRoute);
        return string.IsNullOrWhiteSpace(body) ? dateLine : $"{dateLine}\n{body}";
    }

    public static string BuildTripBodyDescription(string? rawDeliveryNotes, string? rawRoute)
    {
        var bnLine = ExpandDeliveryNotes(rawDeliveryNotes);
        var routeLine = NormalizeRoute(rawRoute);

        var lines = new List<string>();
        if (!string.IsNullOrWhiteSpace(bnLine))
            lines.Add(bnLine);
        if (!string.IsNullOrWhiteSpace(routeLine))
            lines.Add(routeLine);

        return string.Join("\n", lines);
    }

    public static bool TryExtractLeadingDate(string? description, out DateOnly date, out string remainingDescription)
    {
        date = default;
        remainingDescription = description?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(description))
            return false;

        var normalized = description.Replace("\r\n", "\n");
        var nlIdx = normalized.IndexOf('\n');
        var firstLine = (nlIdx >= 0 ? normalized[..nlIdx] : normalized).Trim();

        string[] formats = ["dd/MM/yyyy", "d/M/yyyy", "dd-MM-yyyy", "dd.MM.yyyy", "yyyy-MM-dd"];
        if (DateOnly.TryParseExact(firstLine, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out date))
        {
            remainingDescription = nlIdx >= 0 ? normalized[(nlIdx + 1)..].TrimStart('\n').Trim() : string.Empty;
            return true;
        }

        return false;
    }

    public static string FormatLineDescriptionForExport(DateTime? tripDateUtc, string? description, string? clientTimeZoneId = null)
    {
        var desc = description?.Trim() ?? string.Empty;
        if (!tripDateUtc.HasValue)
            return desc;

        var utc = tripDateUtc.Value.Kind == DateTimeKind.Utc
            ? tripDateUtc.Value
            : DateTime.SpecifyKind(tripDateUtc.Value, DateTimeKind.Utc);

        DateTime localDt;
        try
        {
            var tz = string.IsNullOrWhiteSpace(clientTimeZoneId)
                ? TimeZoneInfo.Utc
                : TimeZoneInfo.FindSystemTimeZoneById(clientTimeZoneId);
            localDt = TimeZoneInfo.ConvertTimeFromUtc(utc, tz);
        }
        catch
        {
            localDt = utc;
        }

        var datePrefix = localDt.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

        // Avoid duplicating date if description already starts with a leading date line
        if (TryExtractLeadingDate(desc, out _, out var bodyWithoutDate))
        {
            return string.IsNullOrWhiteSpace(bodyWithoutDate) ? datePrefix : $"{datePrefix}\n{bodyWithoutDate}";
        }

        return string.IsNullOrWhiteSpace(desc) ? datePrefix : $"{datePrefix}\n{desc}";
    }

    private static string EnsureBnPrefix(string value)
    {
        var trimmed = BnPrefixRegex().Replace(value.Trim(), string.Empty).Trim();
        return string.IsNullOrWhiteSpace(trimmed) ? string.Empty : "B.N." + trimmed;
    }

    // Only treat '-' as a range separator when followed by a short 1-4 digit suffix (not a full 6-12 digit extra bolla)
    [GeneratedRegex(@"(?:B\.?\s*[NMT]\.?[°º:]?\s*|B(?:NT|HP|N)[°º:]?\s*)?(?<start>\d{6,12})\s*(?:(?:AL|A)\s*(?<end>\d{1,9})|-\s*(?<end>\d{1,4})(?!\d))", RegexOptions.IgnoreCase)]
    private static partial Regex RangeRegex();

    [GeneratedRegex(@"\d{6,12}")]
    private static partial Regex ExtraNumberRegex();

    [GeneratedRegex(@"^(?:B\.?\s*[NMT]\.?[°º:]?\s*|B(?:NT|HP|N)[°º:]?\s*)", RegexOptions.IgnoreCase)]
    private static partial Regex BnPrefixRegex();

    [GeneratedRegex(@"^Partenza\s*[-–:]\s*", RegexOptions.IgnoreCase)]
    private static partial Regex OriginPrefixRegex();

    [GeneratedRegex(@"\(?\s*(?<num>\d+)\s*(?:CONS\.?|CNS\.?|SC\.?|SCARICHI|CONSEGNE)\s*\)?", RegexOptions.IgnoreCase)]
    private static partial Regex MultiStopRegex();
}
