using NexVoce.Domain.Entities;
using NexVoce.Domain.Enums;

namespace NexVoce.Domain.Contracts;

public class FlatRateGenerateRequest
{
    public int Year { get; set; } = DateTime.UtcNow.Year;
    public int ClientId { get; set; }
    public string? VersionLabel { get; set; }
    public string? Notes { get; set; }
    public string DepartureLocation { get; set; } = string.Empty;
    public bool IncludeDraftInvoices { get; set; }
    public FlatRateRateMode RateMode { get; set; } = FlatRateRateMode.SingleRate;
    public decimal DailyRate { get; set; }
    public decimal BorderingRegionDailyRate { get; set; }
    public bool UseAiEnrichment { get; set; } = true;
    public int? CreatedByUserId { get; set; }
}

public record FlatRateGenerationProgress(int Percent, string Stage, int CompletedMonths, int TotalMonths);

public record FlatRateGenerationResult(
    bool Success,
    FlatRateExpenseSummary? Summary,
    string? Warning = null,
    string? Error = null);
