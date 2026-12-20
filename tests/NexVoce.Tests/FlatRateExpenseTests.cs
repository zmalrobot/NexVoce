using System.Text;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using NexVoce.Domain.Contracts;
using NexVoce.Domain.Entities;
using NexVoce.Domain.Enums;
using NexVoce.Domain.Services;
using NexVoce.Infrastructure.Ai;
using NexVoce.Infrastructure.Data;
using NexVoce.Infrastructure.Export;
using NexVoce.Infrastructure.Security;
using NexVoce.Infrastructure.Services;

namespace NexVoce.Tests;

public class FlatRateExpenseTests
{
    private sealed class TestDbFactory(DbContextOptions<NexVoceDbContext> options) : IDbContextFactory<NexVoceDbContext>
    {
        public NexVoceDbContext CreateDbContext() => new(options);
    }

    private sealed class FakeProtector : ISecretProtector
    {
        public string Protect(string plaintext) => "ENC:" + plaintext;
        public string Unprotect(string ciphertext) => ciphertext.StartsWith("ENC:") ? ciphertext[4..] : ciphertext;
    }

    private sealed class StubAiClient(Func<string, string> responder) : IAiProviderClient
    {
        public Task<AiConnectionTestResult> TestConnectionAsync(AiProviderConfig config, CancellationToken ct = default) =>
            Task.FromResult(new AiConnectionTestResult(true, "OK"));
        public Task<List<string>> DiscoverStrataModelsAsync(string endpoint, string? apiKey, CancellationToken ct = default) =>
            Task.FromResult(new List<string> { "stub" });
        public Task<AiExtractionResult> AnalyzeAgendaImageAsync(AiProviderConfig config, byte[] imageBytes, string mimeType, CancellationToken ct = default) =>
            Task.FromResult(new AiExtractionResult());
        public Task<string> CompleteJsonAsync(AiProviderConfig config, string systemPrompt, string userPrompt, CancellationToken ct = default) =>
            Task.FromResult(responder(userPrompt));
    }

    [Fact]
    public void Calculator_HandlesSingleRate_ZeroRate_AndTwoTierRegional()
    {
        var summary = new FlatRateExpenseSummary
        {
            Year = 2026,
            RateMode = FlatRateRateMode.TwoTierRegional,
            DailyRate = 92m,
            BorderingRegionDailyRate = 56m,
            Lines =
            [
                new FlatRateExpenseLine { Month = 3, TripDateUtc = new DateTime(2026, 3, 2, 12, 0, 0, DateTimeKind.Utc), Destination = "Pescara", Province = "PE", Days = 2 },
                new FlatRateExpenseLine { Month = 3, TripDateUtc = new DateTime(2026, 3, 5, 12, 0, 0, DateTimeKind.Utc), Destination = "Bologna", Province = "BO", Days = 1 }
            ]
        };

        FlatRateExpenseCalculator.Recalculate(summary, inferTierFromProvince: true);

        Assert.Equal(2, summary.TotalTrips);
        Assert.Equal(3, summary.TotalDays);
        Assert.Equal(184m, summary.Lines[0].DeductionAmount);
        Assert.Equal(FlatRateZoneTier.Standard, summary.Lines[0].ZoneTier);
        Assert.Equal(56m, summary.Lines[1].DeductionAmount);
        Assert.Equal(FlatRateZoneTier.BorderingRegion, summary.Lines[1].ZoneTier);
        Assert.Equal(240m, summary.TotalDeduction);

        // Switch to single rate = 0 (pending MEF decree)
        summary.RateMode = FlatRateRateMode.SingleRate;
        summary.DailyRate = 0m;
        FlatRateExpenseCalculator.Recalculate(summary, inferTierFromProvince: false);
        Assert.Equal(0m, summary.TotalDeduction);

        // Update single rate to 48 EUR/day
        summary.DailyRate = 48m;
        FlatRateExpenseCalculator.Recalculate(summary, inferTierFromProvince: false);
        Assert.Equal(144m, summary.TotalDeduction);

        // Verify empty route fallback never returns item name and known city provinces normalize accurately
        Assert.Equal(string.Empty, FlatRateExpenseCalculator.ExtractFallbackDestination("Partenza - "));
        Assert.Equal("CB", FlatRateExpenseCalculator.NormalizeProvinceForDestination("Campobasso", "MC"));
        Assert.Equal("AQ", FlatRateExpenseCalculator.NormalizeProvinceForDestination("Sulmona", "PE"));
    }

    [Fact]
    public async Task Generator_CombinesDeterministicAndAi_AndFallsBackGracefullyOnAiError()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"nexvoce_flat_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var dbPath = Path.Combine(tempDir, "test.db");
            var options = new DbContextOptionsBuilder<NexVoceDbContext>().UseSqlite($"Data Source={dbPath}").Options;
            var factory = new TestDbFactory(options);

            int clientId;
            await using (var db = factory.CreateDbContext())
            {
                await DatabaseSeeder.EnsureDatabaseAndDefaultsAsync(db);
                var client = new Client { Name = "Cliente Demo S.p.A.", City = "Torino", TimeZoneId = "Europe/Rome" };
                db.Clients.Add(client);
                await db.SaveChangesAsync();
                clientId = client.Id;

                var completedInv = new Invoice
                {
                    InvoiceNumber = "03/26",
                    ClientId = clientId,
                    Status = InvoiceStatus.Completed,
                    IssueDateUtc = new DateTime(2026, 3, 31, 12, 0, 0, DateTimeKind.Utc),
                    Lines =
                    [
                        new InvoiceLine
                        {
                            SortOrder = 1,
                            ItemName = "Km",
                            TripDateUtc = new DateTime(2026, 3, 2, 12, 0, 0, DateTimeKind.Utc),
                            DeliveryNotesExpanded = "B.N.812624662/63/64",
                            RouteText = "Partenza - Martinsicuro+Roseto+Pescara",
                            Description = "B.N.812624662/63/64\nPartenza - Martinsicuro+Roseto+Pescara"
                        },
                        new InvoiceLine
                        {
                            SortOrder = 2,
                            ItemName = "Km",
                            TripDateUtc = new DateTime(2026, 3, 3, 12, 0, 0, DateTimeKind.Utc),
                            DeliveryNotesExpanded = "B.N.812624700/01",
                            RouteText = "Partenza - Bologna",
                            Description = "B.N.812624700/01\nPartenza - Bologna"
                        }
                    ]
                };

                var draftInv = new Invoice
                {
                    InvoiceNumber = "04/26",
                    ClientId = clientId,
                    Status = InvoiceStatus.Draft,
                    IssueDateUtc = new DateTime(2026, 4, 30, 12, 0, 0, DateTimeKind.Utc),
                    Lines =
                    [
                        new InvoiceLine
                        {
                            SortOrder = 1,
                            ItemName = "Km",
                            TripDateUtc = new DateTime(2026, 4, 10, 12, 0, 0, DateTimeKind.Utc),
                            DeliveryNotesExpanded = "B.N.812629001/02",
                            RouteText = "Partenza - Ancona",
                            Description = "B.N.812629001/02\nPartenza - Ancona"
                        }
                    ]
                };

                db.Invoices.AddRange(completedInv, draftInv);
                await db.SaveChangesAsync();
            }

            var settings = new SystemSettingsService(factory, new FakeProtector());
            await settings.SaveAiConfigAsync(new AiProviderConfig
            {
                ProviderType = AiProviderType.StrataLocal,
                StrataEndpoint = "http://127.0.0.1:9999/v1",
                StrataModel = "stub"
            });

            // 1. Mock AI returns structured JSON (even with <think> wrapper); next-day trip gap caps line 0 to 1 day
            var mockAi = new StubAiClient(_ => """
                <think>Analyzing trips...</think>
                {
                  "items": [
                    { "index": 0, "include": true, "destination": "Pescara", "province": "PE", "days": 2, "zoneTier": "standard", "notes": "" },
                    { "index": 1, "include": true, "destination": "Bologna", "province": "BO", "days": 1, "zoneTier": "bordering", "notes": "" }
                  ]
                }
                """);

            var svc = new FlatRateExpenseService(factory, settings, mockAi, NullLogger<FlatRateExpenseService>.Instance);
            var res = await svc.GenerateAsync(new FlatRateGenerateRequest
            {
                Year = 2026,
                ClientId = clientId,
                VersionLabel = "v1-ai",
                IncludeDraftInvoices = false,
                RateMode = FlatRateRateMode.SingleRate,
                DailyRate = 48m,
                UseAiEnrichment = true
            });

            Assert.True(res.Success);
            Assert.NotNull(res.Summary);
            Assert.True(res.Summary!.UsedAiEnrichment);
            Assert.Equal(2, res.Summary.TotalTrips); // Draft invoice excluded
            Assert.Equal("Pescara", res.Summary.Lines[0].Destination);
            Assert.Equal("PE", res.Summary.Lines[0].Province);
            Assert.Equal(1, res.Summary.Lines[0].Days); // Capped to 1 because next trip is next day (March 3)
            Assert.Equal("812624662", res.Summary.Lines[0].DeliveryNoteNumber);
            Assert.Equal(96m, res.Summary.TotalDeduction);

            // 2. Duplicate count check & fallback when AI fails + drafts included
            Assert.Equal(1, await svc.CountExistingAsync(2026, clientId));

            var failingAi = new StubAiClient(_ => throw new HttpRequestException("Connection refused"));
            var svcFallback = new FlatRateExpenseService(factory, settings, failingAi, NullLogger<FlatRateExpenseService>.Instance);
            var resFallback = await svcFallback.GenerateAsync(new FlatRateGenerateRequest
            {
                Year = 2026,
                ClientId = clientId,
                VersionLabel = "v2-fallback",
                IncludeDraftInvoices = true,
                RateMode = FlatRateRateMode.SingleRate,
                DailyRate = 48m,
                UseAiEnrichment = true
            });

            Assert.True(resFallback.Success);
            Assert.NotNull(resFallback.Warning);
            Assert.Equal(3, resFallback.Summary!.TotalTrips); // Includes draft
            Assert.Equal(2, await svc.CountExistingAsync(2026, clientId));
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public void Exporters_GenerateValidXlsxWith13SheetsAndFormulas_AndValidPdf()
    {
        var company = new CompanyProfile
        {
            CompanyName = "Trasporti Demo S.r.l.",
            VatNumber = "12345678901",
            TaxCode = "RSSMRA80A01H501U",
            BusinessRegistryNumber = "Iscr. Impr. Milano n. 12345",
            AddressLine1 = "Via Roma 1",
            PostalCode = "20100",
            City = "Milano",
            Province = "MI"
        };

        var summary = new FlatRateExpenseSummary
        {
            Id = 7,
            Year = 2026,
            DepartureLocation = "MILANO",
            VersionLabel = "Definitivo",
            RateMode = FlatRateRateMode.SingleRate,
            DailyRate = 48m,
            CurrencyCode = "EUR",
            Client = new Client { Name = "Cliente Demo S.p.A.", TimeZoneId = "Europe/Rome" },
            Lines =
            [
                new FlatRateExpenseLine
                {
                    Month = 3,
                    SortOrder = 1,
                    TripDateUtc = new DateTime(2026, 3, 4, 12, 0, 0, DateTimeKind.Utc),
                    Destination = "Pescara",
                    Province = "PE",
                    Days = 2,
                    DeliveryNoteNumber = "812624662"
                }
            ]
        };

        var xlsxBytes = new FlatRateExpenseExcelGenerator().GenerateXlsx(summary, company);
        Assert.True(xlsxBytes.Length > 2000);

        using (var ms = new MemoryStream(xlsxBytes))
        using (var wb = new XLWorkbook(ms))
        {
            Assert.Equal(13, wb.Worksheets.Count);
            Assert.Equal("Riepilogo Annuale", wb.Worksheet(1).Name);
            Assert.Equal("Gennaio", wb.Worksheet(2).Name);
            Assert.Equal("Dicembre", wb.Worksheet(13).Name);

            var marzo = wb.Worksheet("Marzo");
            Assert.Equal("Pescara", marzo.Cell("C11").GetString());
            Assert.Equal("PE", marzo.Cell("G11").GetString());
            Assert.Equal(2, marzo.Cell("I11").GetValue<int>());
            Assert.Equal(96m, marzo.Cell("J11").GetValue<decimal>());
            Assert.Equal("812624662", marzo.Cell("M11").GetString());
            Assert.Equal("SUM(J11:J29)", marzo.Cell("J30").FormulaA1);

            var riepilogo = wb.Worksheet("Riepilogo Annuale");
            Assert.Contains("'Marzo'!J30", riepilogo.Cell("E12").FormulaA1);
        }

        var pdfBytes = new FlatRateExpensePdfGenerator().GeneratePdf(summary, company);
        Assert.True(pdfBytes.Length > 1000);
        Assert.Equal("%PDF-", Encoding.ASCII.GetString(pdfBytes, 0, 5));

        // Empty lines + null fields should not throw
        summary.Lines.Clear();
        summary.Client = null;
        var emptyPdf = new FlatRateExpensePdfGenerator().GeneratePdf(summary, new CompanyProfile());
        Assert.Equal("%PDF-", Encoding.ASCII.GetString(emptyPdf, 0, 5));
    }

    [Fact]
    public async Task DualDbMigration_PreservesFlatRateExpenseSummariesAndLines()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"nexvoce_flatmig_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempRoot);

        try
        {
            var srcPath = Path.Combine(tempRoot, "src.db");
            var dstPath = Path.Combine(tempRoot, "dst.db");
            var cfgPath = Path.Combine(tempRoot, "dbconfig.json");

            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["NexVoce:DatabasePath"] = srcPath,
                    ["NexVoce:DbConfigPath"] = cfgPath
                })
                .Build();

            var store = new JsonDatabaseConfigStore(config, new FakeProtector());
            var factory = new DynamicNexVoceDbContextFactory(store, new SqlitePragmaInterceptor());
            var migrationSvc = new DatabaseMigrationService(store, factory, NullLogger<DatabaseMigrationService>.Instance);

            await using (var db = factory.CreateDbContext())
            {
                await DatabaseSeeder.EnsureDatabaseAndDefaultsAsync(db);
                var client = new Client { Id = 5, Name = "Cliente Migrazione", TimeZoneId = "Europe/Rome" };
                db.Clients.Add(client);
                var summary = new FlatRateExpenseSummary
                {
                    Id = 14,
                    Year = 2026,
                    ClientId = 5,
                    VersionLabel = "MigTest",
                    DailyRate = 48m,
                    TotalTrips = 1,
                    TotalDays = 2,
                    TotalDeduction = 96m,
                    CreatedAtUtc = new DateTime(2026, 6, 1, 10, 0, 0, DateTimeKind.Utc),
                    UpdatedAtUtc = new DateTime(2026, 6, 1, 10, 0, 0, DateTimeKind.Utc),
                    Lines =
                    [
                        new FlatRateExpenseLine
                        {
                            Id = 88,
                            SummaryId = 14,
                            Month = 3,
                            SortOrder = 1,
                            TripDateUtc = new DateTime(2026, 3, 10, 12, 0, 0, DateTimeKind.Utc),
                            Destination = "Pescara",
                            Province = "PE",
                            Days = 2,
                            DailyRateApplied = 48m,
                            DeductionAmount = 96m,
                            DeliveryNoteNumber = "812624662"
                        }
                    ]
                };
                db.FlatRateExpenseSummaries.Add(summary);
                await db.SaveChangesAsync();
            }

            var res = await migrationSvc.MigrateAndSwitchAsync(new DatabaseConfiguration
            {
                Provider = DatabaseProviderType.Sqlite,
                SqlitePath = dstPath
            });
            Assert.True(res.Success, res.Message);

            await using var verify = factory.CreateDbContext();
            var copied = await verify.FlatRateExpenseSummaries.Include(s => s.Lines).SingleAsync(s => s.Id == 14);
            Assert.Equal("MigTest", copied.VersionLabel);
            Assert.Equal(DateTimeKind.Utc, copied.CreatedAtUtc.Kind);
            Assert.Single(copied.Lines);
            Assert.Equal(88, copied.Lines[0].Id);
            Assert.Equal(DateTimeKind.Utc, copied.Lines[0].TripDateUtc.Kind);
        }
        finally
        {
            if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true);
        }
    }
}
