using NexVoce.Domain.Enums;

namespace NexVoce.Domain.Entities;

public class FlatRateExpenseSummary
{
    public int Id { get; set; }
    public int Year { get; set; }
    public int ClientId { get; set; }
    public Client? Client { get; set; }
    public string? VersionLabel { get; set; }
    public string? Notes { get; set; }
    public string DepartureLocation { get; set; } = string.Empty;
    public bool IncludeDraftInvoices { get; set; }
    public FlatRateRateMode RateMode { get; set; } = FlatRateRateMode.SingleRate;
    public decimal DailyRate { get; set; }
    public decimal BorderingRegionDailyRate { get; set; }
    public string CurrencyCode { get; set; } = "EUR";
    public bool UsedAiEnrichment { get; set; }
    public string? AiProviderInfo { get; set; }
    public string? AiWarning { get; set; }
    public int TotalTrips { get; set; }
    public int TotalDays { get; set; }
    public decimal TotalDeduction { get; set; }
    public int? CreatedByUserId { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

    public List<FlatRateExpenseLine> Lines { get; set; } = [];
}

public class FlatRateExpenseLine
{
    public int Id { get; set; }
    public int SummaryId { get; set; }
    public FlatRateExpenseSummary? Summary { get; set; }
    public int? SourceInvoiceId { get; set; }
    public int? SourceInvoiceLineId { get; set; }
    public string? SourceInvoiceNumber { get; set; }
    public int Month { get; set; }
    public int SortOrder { get; set; }
    public DateTime TripDateUtc { get; set; }
    public string Destination { get; set; } = string.Empty;
    public string Province { get; set; } = string.Empty;
    public string? ArrivalNote { get; set; }
    public int Days { get; set; } = 1;
    public FlatRateZoneTier ZoneTier { get; set; } = FlatRateZoneTier.Standard;
    public decimal DailyRateApplied { get; set; }
    public decimal DeductionAmount { get; set; }
    public string DeliveryNoteNumber { get; set; } = string.Empty;
    public string? RawRoute { get; set; }
    public bool IsAiEstimated { get; set; }
    public string? AiNotes { get; set; }
}
