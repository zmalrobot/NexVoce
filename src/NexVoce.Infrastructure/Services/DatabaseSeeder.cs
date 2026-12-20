using Microsoft.EntityFrameworkCore;
using NexVoce.Domain.Entities;
using NexVoce.Domain.Enums;
using NexVoce.Domain.Services;
using NexVoce.Infrastructure.Data;

namespace NexVoce.Infrastructure.Services;

public static class DatabaseSeeder
{
    public static async Task EnsureDatabaseAndDefaultsAsync(NexVoceDbContext db, CancellationToken ct = default)
    {
        if (db.Database.IsSqlite())
        {
            await db.Database.MigrateAsync(ct);
        }
        else
        {
            await db.Database.EnsureCreatedAsync(ct);
            await EnsureMySqlFlatRateSchemaAsync(db, ct);
        }

        if (!await db.Currencies.AnyAsync(ct))
        {
            db.Currencies.AddRange(
                new Currency { Code = "EUR", Symbol = "€", Name = "Euro", DecimalSeparator = ",", ThousandsSeparator = ".", IsDefault = true, IsActive = true },
                new Currency { Code = "USD", Symbol = "$", Name = "US Dollar", DecimalSeparator = ".", ThousandsSeparator = ",", IsDefault = false, IsActive = true },
                new Currency { Code = "GBP", Symbol = "£", Name = "British Pound", DecimalSeparator = ".", ThousandsSeparator = ",", IsDefault = false, IsActive = true },
                new Currency { Code = "CHF", Symbol = "CHF", Name = "Swiss Franc", DecimalSeparator = ".", ThousandsSeparator = "'", IsDefault = false, IsActive = true }
            );
        }

        if (!await db.Products.AnyAsync(ct))
        {
            db.Products.AddRange(
                new ProductService { Name = "Km", Family = "Trasporti", Unit = "Km", BasePrice = 0.92m, DescriptionTemplate = "B.N.\nPartenza - ", IsActive = true },
                new ProductService { Name = "Consegna", Family = "Trasporti", Unit = "Pz", BasePrice = 25.00m, DescriptionTemplate = "Prezzo alla consegna", IsActive = true },
                new ProductService { Name = "Forfait", Family = "Trasporti", Unit = "Forfait", BasePrice = 250.00m, IsActive = true },
                new ProductService { Name = "Ritiro clienti", Family = "Trasporti", Unit = "Viaggio", BasePrice = 150.00m, DescriptionTemplate = "Prezzo per il ritiro", IsActive = true },
                new ProductService { Name = "Ritiro fornitori", Family = "Trasporti", Unit = "Viaggio", BasePrice = 150.00m, DescriptionTemplate = "Prezzo per il ritiro", IsActive = true }
            );
        }

        if (!await db.InvoiceComponents.AnyAsync(ct))
        {
            db.InvoiceComponents.AddRange(
                new InvoiceComponent { Name = "IVA Ordinaria 22%", Type = InvoiceComponentType.VatRate, Value = 22m, IsDefault = true, IsActive = true, Description = "Aliquota IVA ordinaria" },
                new InvoiceComponent { Name = "Esente / Non Imponibile 0%", Type = InvoiceComponentType.VatRate, Value = 0m, VatNature = "N3.1", IsDefault = false, IsActive = true, Description = "Operazione non imponibile" },
                new InvoiceComponent { Name = "Sconto Abituale 2%", Type = InvoiceComponentType.DiscountPercent, Value = 2m, IsDefault = true, IsActive = true, Description = "Sconto contrattuale 2%" },
                new InvoiceComponent { Name = "Rincaro spese gasolio (€)", Type = InvoiceComponentType.SurchargeValue, Value = 0m, IsDefault = false, IsActive = true, Description = "Rincaro spese gasolio: " },
                new InvoiceComponent { Name = "Rincaro spese gasolio (%)", Type = InvoiceComponentType.SurchargePercent, Value = 0m, IsDefault = false, IsActive = true, Description = "Rincaro spese gasolio: " },
                new InvoiceComponent { Name = "Arrotondamento Euro", Type = InvoiceComponentType.Rounding, Value = 0m, IsDefault = false, IsActive = true, Description = "Euro di arrotondamento" }
            );
        }

        await db.SaveChangesAsync(ct);

        await BackfillInvoiceLineDatesAndSortAsync(db, ct);
    }

    /// <summary>
    /// Idempotent backfill for existing invoices: extracts leading DD/MM/YYYY from line descriptions into TripDateUtc,
    /// removes the duplicated date line from Description, and sorts lines chronologically by TripDateUtc.
    /// </summary>
    public static async Task BackfillInvoiceLineDatesAndSortAsync(NexVoceDbContext db, CancellationToken ct = default)
    {
        var invoices = await db.Invoices
            .Include(i => i.Lines)
            .ToListAsync(ct);

        var changed = false;
        foreach (var inv in invoices)
        {
            if (inv.Lines.Count == 0) continue;

            foreach (var line in inv.Lines)
            {
                if (AgendaNormalizer.TryExtractLeadingDate(line.Description, out var extractedDate, out var body))
                {
                    var expectedUtc = DateTime.SpecifyKind(extractedDate.ToDateTime(new TimeOnly(12, 0)), DateTimeKind.Utc);
                    if (line.TripDateUtc != expectedUtc)
                    {
                        line.TripDateUtc = expectedUtc;
                        changed = true;
                    }
                    if (line.Description != body)
                    {
                        line.Description = body;
                        changed = true;
                    }
                }
            }

            var ordered = inv.Lines
                .OrderBy(l => l.TripDateUtc ?? DateTime.MaxValue)
                .ThenBy(l => l.SortOrder)
                .ThenBy(l => l.Id)
                .ToList();

            for (var i = 0; i < ordered.Count; i++)
            {
                if (ordered[i].SortOrder != i + 1)
                {
                    ordered[i].SortOrder = i + 1;
                    changed = true;
                }
            }
        }

        if (changed)
        {
            await db.SaveChangesAsync(ct);
        }
    }

    private static async Task EnsureMySqlFlatRateSchemaAsync(NexVoceDbContext db, CancellationToken ct)
    {
        // Idempotent upgrade for existing MySQL databases where EnsureCreatedAsync is a no-op
        var conn = db.Database.GetDbConnection();
        if (conn.State != System.Data.ConnectionState.Open)
            await conn.OpenAsync(ct);

        // 1. Add BusinessRegistryNumber column to CompanyProfiles if missing
        await using (var checkCmd = conn.CreateCommand())
        {
            checkCmd.CommandText = """
                SELECT COUNT(*) FROM information_schema.COLUMNS
                WHERE TABLE_SCHEMA = DATABASE()
                  AND TABLE_NAME = 'CompanyProfiles'
                  AND COLUMN_NAME = 'BusinessRegistryNumber';
                """;
            var exists = Convert.ToInt64(await checkCmd.ExecuteScalarAsync(ct) ?? 0L) > 0;
            if (!exists)
            {
                await using var alterCmd = conn.CreateCommand();
                alterCmd.CommandText = "ALTER TABLE `CompanyProfiles` ADD COLUMN `BusinessRegistryNumber` varchar(128) NULL;";
                await alterCmd.ExecuteNonQueryAsync(ct);
            }
        }

        // 2. Create FlatRateExpenseSummaries & FlatRateExpenseLines if missing
        await using (var createSummaries = conn.CreateCommand())
        {
            createSummaries.CommandText = """
                CREATE TABLE IF NOT EXISTS `FlatRateExpenseSummaries` (
                    `Id` int NOT NULL AUTO_INCREMENT,
                    `Year` int NOT NULL,
                    `ClientId` int NOT NULL,
                    `VersionLabel` varchar(128) NULL,
                    `Notes` longtext NULL,
                    `DepartureLocation` varchar(128) NOT NULL,
                    `IncludeDraftInvoices` tinyint(1) NOT NULL,
                    `RateMode` int NOT NULL,
                    `DailyRate` decimal(18,2) NOT NULL,
                    `BorderingRegionDailyRate` decimal(18,2) NOT NULL,
                    `CurrencyCode` varchar(8) NOT NULL,
                    `UsedAiEnrichment` tinyint(1) NOT NULL,
                    `AiProviderInfo` varchar(160) NULL,
                    `AiWarning` longtext NULL,
                    `TotalTrips` int NOT NULL,
                    `TotalDays` int NOT NULL,
                    `TotalDeduction` decimal(18,2) NOT NULL,
                    `CreatedByUserId` int NULL,
                    `CreatedAtUtc` datetime(6) NOT NULL,
                    `UpdatedAtUtc` datetime(6) NOT NULL,
                    PRIMARY KEY (`Id`),
                    KEY `IX_FlatRateExpenseSummaries_Year_ClientId` (`Year`, `ClientId`),
                    KEY `IX_FlatRateExpenseSummaries_ClientId` (`ClientId`),
                    CONSTRAINT `FK_FlatRateExpenseSummaries_Clients_ClientId` FOREIGN KEY (`ClientId`) REFERENCES `Clients` (`Id`) ON DELETE RESTRICT
                );
                """;
            await createSummaries.ExecuteNonQueryAsync(ct);
        }

        await using (var createLines = conn.CreateCommand())
        {
            createLines.CommandText = """
                CREATE TABLE IF NOT EXISTS `FlatRateExpenseLines` (
                    `Id` int NOT NULL AUTO_INCREMENT,
                    `SummaryId` int NOT NULL,
                    `SourceInvoiceId` int NULL,
                    `SourceInvoiceLineId` int NULL,
                    `SourceInvoiceNumber` varchar(64) NULL,
                    `Month` int NOT NULL,
                    `SortOrder` int NOT NULL,
                    `TripDateUtc` datetime(6) NOT NULL,
                    `Destination` varchar(200) NOT NULL,
                    `Province` varchar(8) NOT NULL,
                    `ArrivalNote` varchar(64) NULL,
                    `Days` int NOT NULL,
                    `ZoneTier` int NOT NULL,
                    `DailyRateApplied` decimal(18,2) NOT NULL,
                    `DeductionAmount` decimal(18,2) NOT NULL,
                    `DeliveryNoteNumber` varchar(32) NOT NULL,
                    `RawRoute` longtext NULL,
                    `IsAiEstimated` tinyint(1) NOT NULL,
                    `AiNotes` longtext NULL,
                    PRIMARY KEY (`Id`),
                    KEY `IX_FlatRateExpenseLines_SummaryId_Month_SortOrder` (`SummaryId`, `Month`, `SortOrder`),
                    CONSTRAINT `FK_FlatRateExpenseLines_FlatRateExpenseSummaries_SummaryId` FOREIGN KEY (`SummaryId`) REFERENCES `FlatRateExpenseSummaries` (`Id`) ON DELETE CASCADE
                );
                """;
            await createLines.ExecuteNonQueryAsync(ct);
        }
    }
}
