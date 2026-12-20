using NexVoce.Domain.Enums;

namespace NexVoce.Domain.Entities;

public class AppUser
{
    public int Id { get; set; }
    public string Username { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public UserRole Role { get; set; } = UserRole.Viewer;
    public bool IsActive { get; set; } = true;
    public string PreferredLanguage { get; set; } = "it";
    public bool PreferredDarkMode { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? LastLoginAtUtc { get; set; }
}

public class CompanyProfile
{
    public int Id { get; set; }
    public string CompanyName { get; set; } = string.Empty;
    public string VatNumber { get; set; } = string.Empty;
    public string TaxCode { get; set; } = string.Empty;
    public string? BusinessRegistryNumber { get; set; }
    public string RegimeFiscale { get; set; } = "RF01";
    public string AddressLine1 { get; set; } = string.Empty;
    public string? AddressLine2 { get; set; }
    public string City { get; set; } = string.Empty;
    public string Province { get; set; } = string.Empty;
    public string PostalCode { get; set; } = string.Empty;
    public string Country { get; set; } = "IT";
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? PecEmail { get; set; }
    public string? Iban { get; set; }
    public string PaymentMethodCode { get; set; } = "MP05";
    public string PaymentMethodDescription { get; set; } = "Bonifico bancario";
    public string? LogoPath { get; set; }
    public string DefaultCurrencyCode { get; set; } = "EUR";
    public decimal DefaultVatRate { get; set; } = 22m;
    public decimal DefaultDiscountPercent { get; set; } = 2m;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}

public class Currency
{
    public int Id { get; set; }
    public string Code { get; set; } = "EUR";
    public string Symbol { get; set; } = "€";
    public string Name { get; set; } = "Euro";
    public string DecimalSeparator { get; set; } = ",";
    public string ThousandsSeparator { get; set; } = ".";
    public bool IsDefault { get; set; }
    public bool IsActive { get; set; } = true;
}

public class Client
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string VatNumber { get; set; } = string.Empty;
    public string? TaxCode { get; set; }
    public string SdiCode { get; set; } = "0000000";
    public string? PecEmail { get; set; }
    public string AddressLine1 { get; set; } = string.Empty;
    public string? AddressLine2 { get; set; }
    public string City { get; set; } = string.Empty;
    public string Province { get; set; } = string.Empty;
    public string PostalCode { get; set; } = string.Empty;
    public string Country { get; set; } = "IT";
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string TimeZoneId { get; set; } = "Europe/Rome";
    public string DefaultCurrencyCode { get; set; } = "EUR";
    public decimal? DefaultDiscountPercent { get; set; }
    public string? DefaultOrderNumber { get; set; }
    public string? Notes { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}

public class ProductService
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Family { get; set; } = "Trasporti";
    public string Unit { get; set; } = "Km";
    public decimal BasePrice { get; set; }
    public string? DescriptionTemplate { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}

public class InvoiceComponent
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public InvoiceComponentType Type { get; set; } = InvoiceComponentType.VatRate;
    public decimal Value { get; set; }
    public string? VatNature { get; set; }
    public string? Description { get; set; }
    public bool IsDefault { get; set; }
    public bool IsActive { get; set; } = true;
}

public class SystemSetting
{
    public string Key { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
    public bool IsEncrypted { get; set; }
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}
