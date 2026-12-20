using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using NexVoce.Domain.Entities;

namespace NexVoce.Infrastructure.Data;

public class SqlitePragmaInterceptor : DbConnectionInterceptor
{
    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        ApplyPragmas(connection);
        base.ConnectionOpened(connection, eventData);
    }

    public override async Task ConnectionOpenedAsync(
        DbConnection connection,
        ConnectionEndEventData eventData,
        CancellationToken cancellationToken = default)
    {
        await ApplyPragmasAsync(connection, cancellationToken);
        await base.ConnectionOpenedAsync(connection, eventData, cancellationToken);
    }

    private static void ApplyPragmas(DbConnection connection)
    {
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "PRAGMA journal_mode=WAL; PRAGMA busy_timeout=10000; PRAGMA foreign_keys=ON; PRAGMA synchronous=NORMAL;";
        cmd.ExecuteNonQuery();
    }

    private static async Task ApplyPragmasAsync(DbConnection connection, CancellationToken ct)
    {
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "PRAGMA journal_mode=WAL; PRAGMA busy_timeout=10000; PRAGMA foreign_keys=ON; PRAGMA synchronous=NORMAL;";
        await cmd.ExecuteNonQueryAsync(ct);
    }
}

public class NexVoceDbContext(DbContextOptions<NexVoceDbContext> options) : DbContext(options)
{
    public DbSet<AppUser> Users => Set<AppUser>();
    public DbSet<CompanyProfile> CompanyProfiles => Set<CompanyProfile>();
    public DbSet<Currency> Currencies => Set<Currency>();
    public DbSet<Client> Clients => Set<Client>();
    public DbSet<ProductService> Products => Set<ProductService>();
    public DbSet<InvoiceComponent> InvoiceComponents => Set<InvoiceComponent>();
    public DbSet<Invoice> Invoices => Set<Invoice>();
    public DbSet<InvoiceLine> InvoiceLines => Set<InvoiceLine>();
    public DbSet<AiProcessingJob> AiJobs => Set<AiProcessingJob>();
    public DbSet<AiProcessingJobItem> AiJobItems => Set<AiProcessingJobItem>();
    public DbSet<SystemSetting> SystemSettings => Set<SystemSetting>();
    public DbSet<FlatRateExpenseSummary> FlatRateExpenseSummaries => Set<FlatRateExpenseSummary>();
    public DbSet<FlatRateExpenseLine> FlatRateExpenseLines => Set<FlatRateExpenseLine>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<decimal>().HavePrecision(18, 2);
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
        configurationBuilder.Properties<DateTime?>().HaveConversion<NullableUtcDateTimeConverter>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<AppUser>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.Username).IsUnique();
            e.HasIndex(x => x.Email).IsUnique();
            e.Property(x => x.Username).HasMaxLength(64).IsRequired();
            e.Property(x => x.FullName).HasMaxLength(128).IsRequired();
            e.Property(x => x.Email).HasMaxLength(160).IsRequired();
            e.Property(x => x.PreferredLanguage).HasMaxLength(10);
        });

        modelBuilder.Entity<CompanyProfile>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.CompanyName).HasMaxLength(200).IsRequired();
            e.Property(x => x.VatNumber).HasMaxLength(32);
            e.Property(x => x.TaxCode).HasMaxLength(32);
            e.Property(x => x.BusinessRegistryNumber).HasMaxLength(128);
            e.Property(x => x.RegimeFiscale).HasMaxLength(8);
            e.Property(x => x.Country).HasMaxLength(4);
            e.Property(x => x.DefaultCurrencyCode).HasMaxLength(8);
        });

        modelBuilder.Entity<Currency>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.Code).IsUnique();
            e.Property(x => x.Code).HasMaxLength(8).IsRequired();
            e.Property(x => x.Symbol).HasMaxLength(8).IsRequired();
            e.Property(x => x.Name).HasMaxLength(64).IsRequired();
        });

        modelBuilder.Entity<Client>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.Name);
            e.Property(x => x.Name).HasMaxLength(200).IsRequired();
            e.Property(x => x.VatNumber).HasMaxLength(32);
            e.Property(x => x.SdiCode).HasMaxLength(16);
            e.Property(x => x.TimeZoneId).HasMaxLength(64);
            e.Property(x => x.DefaultCurrencyCode).HasMaxLength(8);
        });

        modelBuilder.Entity<ProductService>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).HasMaxLength(128).IsRequired();
            e.Property(x => x.Family).HasMaxLength(64);
            e.Property(x => x.Unit).HasMaxLength(32);
        });

        modelBuilder.Entity<InvoiceComponent>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).HasMaxLength(128).IsRequired();
            e.Property(x => x.VatNature).HasMaxLength(16);
        });

        modelBuilder.Entity<Invoice>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.InvoiceNumber);
            e.HasIndex(x => x.IssueDateUtc);
            e.HasIndex(x => x.Status);
            e.Property(x => x.InvoiceNumber).HasMaxLength(64).IsRequired();
            e.Property(x => x.CurrencyCode).HasMaxLength(8);
            e.HasOne(x => x.Client)
                .WithMany()
                .HasForeignKey(x => x.ClientId)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.Lines)
                .WithOne(l => l.Invoice)
                .HasForeignKey(l => l.InvoiceId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<InvoiceLine>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.InvoiceId, x.SortOrder });
            e.Property(x => x.ItemName).HasMaxLength(128).IsRequired();
            e.Property(x => x.Quantity).HasPrecision(18, 4);
        });

        modelBuilder.Entity<AiProcessingJob>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.JobCode).IsUnique();
            e.HasIndex(x => x.Status);
            e.Property(x => x.JobCode).HasMaxLength(32).IsRequired();
            e.HasOne(x => x.Client)
                .WithMany()
                .HasForeignKey(x => x.ClientId)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Invoice)
                .WithMany()
                .HasForeignKey(x => x.InvoiceId)
                .OnDelete(DeleteBehavior.SetNull);
            e.HasMany(x => x.Items)
                .WithOne(i => i.Job)
                .HasForeignKey(i => i.JobId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<AiProcessingJobItem>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.JobId, x.Status });
            e.Property(x => x.OriginalFileName).HasMaxLength(260).IsRequired();
        });

        modelBuilder.Entity<SystemSetting>(e =>
        {
            e.HasKey(x => x.Key);
            e.Property(x => x.Key).HasMaxLength(128).IsRequired();
        });

        modelBuilder.Entity<FlatRateExpenseSummary>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.Year, x.ClientId });
            e.Property(x => x.VersionLabel).HasMaxLength(128);
            e.Property(x => x.DepartureLocation).HasMaxLength(128);
            e.Property(x => x.CurrencyCode).HasMaxLength(8);
            e.Property(x => x.AiProviderInfo).HasMaxLength(160);
            e.HasOne(x => x.Client)
                .WithMany()
                .HasForeignKey(x => x.ClientId)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.Lines)
                .WithOne(l => l.Summary)
                .HasForeignKey(l => l.SummaryId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<FlatRateExpenseLine>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.SummaryId, x.Month, x.SortOrder });
            e.Property(x => x.SourceInvoiceNumber).HasMaxLength(64);
            e.Property(x => x.Destination).HasMaxLength(200).IsRequired();
            e.Property(x => x.Province).HasMaxLength(8);
            e.Property(x => x.ArrivalNote).HasMaxLength(64);
            e.Property(x => x.DeliveryNoteNumber).HasMaxLength(32);
        });
    }
}

internal sealed class UtcDateTimeConverter() : ValueConverter<DateTime, DateTime>(
    v => v.Kind == DateTimeKind.Utc ? v : DateTime.SpecifyKind(v, DateTimeKind.Utc),
    v => DateTime.SpecifyKind(v, DateTimeKind.Utc));

internal sealed class NullableUtcDateTimeConverter() : ValueConverter<DateTime?, DateTime?>(
    v => v.HasValue ? (v.Value.Kind == DateTimeKind.Utc ? v.Value : DateTime.SpecifyKind(v.Value, DateTimeKind.Utc)) : null,
    v => v.HasValue ? DateTime.SpecifyKind(v.Value, DateTimeKind.Utc) : null);
