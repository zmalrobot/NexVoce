namespace NexVoce.Domain.Enums;

public enum UserRole
{
    Viewer = 0,
    Editor = 1,
    Admin = 2
}

public enum InvoiceStatus
{
    Draft = 0,
    Processing = 1,
    Completed = 2
}

public enum AiProviderType
{
    GoogleAi = 0,
    StrataLocal = 1
}

public enum AiJobStatus
{
    Pending = 0,
    ExtractingFrames = 1,
    Processing = 2,
    Completed = 3,
    CompletedWithErrors = 4,
    Failed = 5,
    Cancelled = 6
}

public enum AiJobItemStatus
{
    Pending = 0,
    Processing = 1,
    Completed = 2,
    Failed = 3,
    Skipped = 4
}

public enum AiPageClassification
{
    Unknown = 0,
    Trip = 1,
    MonthlySummary = 2,
    MixedTripAndSummary = 3,
    Ignore = 4
}

public enum InvoiceComponentType
{
    VatRate = 0,
    DiscountPercent = 1,
    DiscountAmount = 2,
    Rounding = 3,
    SurchargeValue = 4,
    SurchargePercent = 5
}

public enum FlatRateRateMode
{
    SingleRate = 0,
    TwoTierRegional = 1
}

public enum FlatRateZoneTier
{
    Standard = 0,
    BorderingRegion = 1
}
