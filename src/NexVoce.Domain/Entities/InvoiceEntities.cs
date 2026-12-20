using NexVoce.Domain.Enums;

namespace NexVoce.Domain.Entities;

public class Invoice
{
    public int Id { get; set; }
    public string InvoiceNumber { get; set; } = string.Empty;
    public string? OrderNumber { get; set; }
    public int ClientId { get; set; }
    public Client? Client { get; set; }
    public DateTime IssueDateUtc { get; set; } = DateTime.UtcNow;
    public DateTime? DueDateUtc { get; set; }
    public InvoiceStatus Status { get; set; } = InvoiceStatus.Draft;
    public bool IsAiProcessed { get; set; }
    public bool IsCourtesyCopy { get; set; } = true;
    public string CurrencyCode { get; set; } = "EUR";

    // Fiscal components
    public decimal DiscountPercent { get; set; } = 2m;
    public decimal DiscountAmount { get; set; }
    public decimal RoundingEuro { get; set; }
    public string? SurchargeDescription { get; set; }
    public decimal SurchargeValue { get; set; }
    public decimal SurchargePercent { get; set; }
    public decimal VatRatePercent { get; set; } = 22m;
    public string? VatNature { get; set; }

    // Payment metadata (FatturaPA)
    public string PaymentMethodCode { get; set; } = "MP05";
    public string? PaymentMethodDescription { get; set; }
    public string? Iban { get; set; }
    public string? Notes { get; set; }

    // Calculated totals (always recomputed via InvoiceCalculator)
    public decimal Subtotal { get; set; }
    public decimal DiscountValueCalculated { get; set; }
    public decimal DiscountedSubtotal { get; set; }
    public decimal SurchargePercentCalculated { get; set; }
    public decimal TaxableFinal { get; set; }
    public decimal VatAmount { get; set; }
    public decimal TotalAmount { get; set; }

    // Monthly summary cross-check metadata from AI
    public int? MonthlySummaryExpectedCount { get; set; }
    public decimal? MonthlySummaryExpectedSubtotal { get; set; }
    public string? MonthlySummaryWarning { get; set; }

    public int? SourceJobId { get; set; }
    public int? CreatedByUserId { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

    public List<InvoiceLine> Lines { get; set; } = new();
}

public class InvoiceLine
{
    public int Id { get; set; }
    public int InvoiceId { get; set; }
    public Invoice? Invoice { get; set; }
    public int SortOrder { get; set; }
    public int? ProductServiceId { get; set; }
    public string ItemName { get; set; } = "Km";
    public string Description { get; set; } = string.Empty;
    public decimal Quantity { get; set; } = 1m;
    public string? Unit { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal LineTotal { get; set; }

    // Agenda / AI source metadata
    public DateTime? TripDateUtc { get; set; }
    public string? DeliveryNotesRaw { get; set; }
    public string? DeliveryNotesExpanded { get; set; }
    public string? RouteText { get; set; }
    public string? SourceImagePath { get; set; }
    public int? SourceJobItemId { get; set; }
    public double? AiConfidence { get; set; }
    public string? AiNotes { get; set; }
}

public class AiProcessingJob
{
    public int Id { get; set; }
    public string JobCode { get; set; } = string.Empty;
    public int ClientId { get; set; }
    public Client? Client { get; set; }
    public int? InvoiceId { get; set; }
    public Invoice? Invoice { get; set; }
    public string TargetInvoiceNumber { get; set; } = string.Empty;
    public string? TargetOrderNumber { get; set; }
    public AiProviderType ProviderType { get; set; }
    public string ModelName { get; set; } = string.Empty;
    public AiJobStatus Status { get; set; } = AiJobStatus.Pending;
    public int TotalItems { get; set; }
    public int ProcessedItems { get; set; }
    public int FailedItems { get; set; }
    public int IgnoredItems { get; set; }
    public string? ThumbnailPath { get; set; }
    public string? ErrorMessage { get; set; }
    public int? CreatedByUserId { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? StartedAtUtc { get; set; }
    public DateTime? CompletedAtUtc { get; set; }

    public List<AiProcessingJobItem> Items { get; set; } = new();
}

public class AiProcessingJobItem
{
    public int Id { get; set; }
    public int JobId { get; set; }
    public AiProcessingJob? Job { get; set; }
    public int SortOrder { get; set; }
    public string OriginalFileName { get; set; } = string.Empty;
    public string StoredFilePath { get; set; } = string.Empty;
    public string MimeType { get; set; } = "image/jpeg";
    public AiJobItemStatus Status { get; set; } = AiJobItemStatus.Pending;
    public AiPageClassification Classification { get; set; } = AiPageClassification.Unknown;
    public int RetryCount { get; set; }
    public string? RawAiResponse { get; set; }
    public string? ExtractedJson { get; set; }
    public string? ErrorMessage { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? ProcessedAtUtc { get; set; }
}
