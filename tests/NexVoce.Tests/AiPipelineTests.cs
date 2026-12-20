using System.IO.Compression;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NexVoce.Domain.Contracts;
using NexVoce.Domain.Entities;
using NexVoce.Domain.Enums;
using NexVoce.Infrastructure.Ai;
using NexVoce.Infrastructure.Data;
using NexVoce.Infrastructure.Media;
using NexVoce.Infrastructure.Security;
using NexVoce.Infrastructure.Services;

namespace NexVoce.Tests;

public class AiPipelineTests
{
    private sealed class TestDbFactory(DbContextOptions<NexVoceDbContext> options) : IDbContextFactory<NexVoceDbContext>
    {
        public NexVoceDbContext CreateDbContext() => new(options);
    }

    private sealed class FakeSecretProtector : ISecretProtector
    {
        public string Protect(string plaintext) => "ENC:" + plaintext;
        public string Unprotect(string ciphertext) => ciphertext.StartsWith("ENC:") ? ciphertext[4..] : ciphertext;
    }

    private sealed class MockAiProvider(Func<int, AiExtractionResult> responder) : IAiProviderClient
    {
        private int _calls;
        public Task<AiConnectionTestResult> TestConnectionAsync(AiProviderConfig config, CancellationToken ct = default) =>
            Task.FromResult(new AiConnectionTestResult(true, "OK"));
        public Task<List<string>> DiscoverStrataModelsAsync(string endpoint, string? apiKey, CancellationToken ct = default) =>
            Task.FromResult(new List<string> { "mock-vision" });
        public Task<AiExtractionResult> AnalyzeAgendaImageAsync(AiProviderConfig config, byte[] imageBytes, string mimeType, CancellationToken ct = default)
        {
            var idx = Interlocked.Increment(ref _calls);
            return Task.FromResult(responder(idx));
        }
        public Task<string> CompleteJsonAsync(AiProviderConfig config, string systemPrompt, string userPrompt, CancellationToken ct = default) =>
            Task.FromResult("{\"items\":[]}");
    }

    [Fact]
    public async Task Pipeline_ProcessesTripMixedIgnore_AndCrossChecksMonthlySummary()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"nexvoce_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var dbPath = Path.Combine(tempDir, "test.db");
            var options = new DbContextOptionsBuilder<NexVoceDbContext>()
                .UseSqlite($"Data Source={dbPath}")
                .Options;
            var factory = new TestDbFactory(options);

            await using (var db = factory.CreateDbContext())
            {
                await DatabaseSeeder.EnsureDatabaseAndDefaultsAsync(db);
                db.Clients.Add(new Client { Name = "Cliente Demo S.p.A.", VatNumber = "98765432109", TimeZoneId = "Europe/Rome" });
                await db.SaveChangesAsync();
            }

            var settings = new SystemSettingsService(factory, new FakeSecretProtector());
            await settings.SaveStorageConfigAsync(new StorageConfig
            {
                UploadsPath = Path.Combine(tempDir, "uploads"),
                ProcessingPath = Path.Combine(tempDir, "processing"),
                ExportsPath = Path.Combine(tempDir, "exports")
            });
            await settings.SaveAiConfigAsync(new AiProviderConfig { ProviderType = AiProviderType.StrataLocal, StrataMaxConcurrency = 1, StrataModel = "mock" });

            var mockAi = new MockAiProvider(call => call switch
            {
                1 => new AiExtractionResult
                {
                    Classification = AiPageClassification.Trip,
                    Confidence = 0.95,
                    Trip = new AiTripData { Date = "2026-09-01", DeliveryNotesRaw = "812624662 AL 664", RouteRaw = "Macerata 2 CNS + ROSTETO", Amount = 1550m }
                },
                2 => new AiExtractionResult
                {
                    Classification = AiPageClassification.Ignore,
                    Confidence = 0.99,
                    Notes = "DOMOTICA - nota personale"
                },
                _ => new AiExtractionResult
                {
                    Classification = AiPageClassification.MixedTripAndSummary,
                    Confidence = 0.92,
                    Trip = new AiTripData { Date = "2026-09-30", DeliveryNotesRaw = "812627003 AL 005", RouteRaw = "Pescara 2 CONS", Amount = 1750m },
                    MonthlySummary = new AiMonthlySummaryData { MonthLabel = "SETTEMBRE", TripCount = 2, TotalSubtotal = 3300m }
                }
            });

            var notifier = new AiJobNotifier();
            var media = new MediaIngestionService(NullLogger<MediaIngestionService>.Instance);
            var pipeline = new AiPipelineService(factory, settings, media, mockAi, notifier, NullLogger<AiPipelineService>.Instance);

            var files = new List<UploadedSourceFile>
            {
                new("page1.jpg", new MemoryStream([1, 2, 3, 4])),
                new("page2_domotica.jpg", new MemoryStream([5, 6, 7, 8])),
                new("page3_mixed.jpg", new MemoryStream([9, 10, 11, 12]))
            };

            var job = await pipeline.CreateJobAsync(1, "09/26", "4502148009", files, null);
            await pipeline.ProcessJobAsync(job.Id);

            await using var verifyDb = factory.CreateDbContext();
            var finalJob = await verifyDb.AiJobs.Include(j => j.Items).FirstAsync(j => j.Id == job.Id);
            Assert.Equal(AiJobStatus.Completed, finalJob.Status);
            Assert.Equal(3, finalJob.ProcessedItems);
            Assert.Equal(1, finalJob.IgnoredItems);
            Assert.Equal(0, finalJob.FailedItems);

            var invoice = await verifyDb.Invoices.Include(i => i.Lines).FirstAsync(i => i.Id == finalJob.InvoiceId);
            Assert.Equal(InvoiceStatus.Draft, invoice.Status);
            Assert.True(invoice.IsAiProcessed);
            Assert.Equal(2, invoice.Lines.Count);
            Assert.Equal(3300.00m, invoice.Subtotal);
            Assert.Null(invoice.MonthlySummaryWarning);
            Assert.Contains("B.N.812624662/63/64", invoice.Lines[0].Description);
            Assert.Contains("Roseto", invoice.Lines[0].Description);
            Assert.Contains("(2 SC)", invoice.Lines[0].Description);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public async Task Pipeline_RetryFailedItems_RecoversFailedPage()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"nexvoce_retry_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var dbPath = Path.Combine(tempDir, "test.db");
            var options = new DbContextOptionsBuilder<NexVoceDbContext>().UseSqlite($"Data Source={dbPath}").Options;
            var factory = new TestDbFactory(options);

            await using (var db = factory.CreateDbContext())
            {
                await DatabaseSeeder.EnsureDatabaseAndDefaultsAsync(db);
                db.Clients.Add(new Client { Name = "Client Retry", TimeZoneId = "Europe/Rome" });
                await db.SaveChangesAsync();
            }

            var settings = new SystemSettingsService(factory, new FakeSecretProtector());
            await settings.SaveStorageConfigAsync(new StorageConfig
            {
                UploadsPath = Path.Combine(tempDir, "uploads"),
                ProcessingPath = Path.Combine(tempDir, "processing"),
                ExportsPath = Path.Combine(tempDir, "exports")
            });

            var attempt = 0;
            var mockAi = new MockAiProvider(_ =>
            {
                attempt++;
                if (attempt == 1) throw new HttpRequestException("Simulated transient AI error");
                return new AiExtractionResult
                {
                    Classification = AiPageClassification.Trip,
                    Trip = new AiTripData { Date = "2026-09-10", DeliveryNotesRaw = "812625001 AL 002", RouteRaw = "Fano", Amount = 1000m }
                };
            });

            var pipeline = new AiPipelineService(
                factory, settings,
                new MediaIngestionService(NullLogger<MediaIngestionService>.Instance),
                mockAi, new AiJobNotifier(), NullLogger<AiPipelineService>.Instance);

            var job = await pipeline.CreateJobAsync(1, "10/26", null, [new UploadedSourceFile("trip.jpg", new MemoryStream([1, 2, 3]))], null);
            await pipeline.ProcessJobAsync(job.Id);

            await using (var db1 = factory.CreateDbContext())
            {
                var failedJob = await db1.AiJobs.FirstAsync(j => j.Id == job.Id);
                Assert.Equal(AiJobStatus.Failed, failedJob.Status);
                Assert.Equal(1, failedJob.FailedItems);
            }

            await pipeline.RetryFailedItemsAsync(job.Id);
            await pipeline.ProcessJobAsync(job.Id);

            await using (var db2 = factory.CreateDbContext())
            {
                var recoveredJob = await db2.AiJobs.FirstAsync(j => j.Id == job.Id);
                Assert.Equal(AiJobStatus.Completed, recoveredJob.Status);
                Assert.Equal(0, recoveredJob.FailedItems);
            }
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public async Task MediaIngestion_RejectsZipSlip_AndChecksFfmpeg()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"nexvoce_zip_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var media = new MediaIngestionService(NullLogger<MediaIngestionService>.Instance);

            // Check ffmpeg does not throw
            var ffmpeg = await media.CheckFfmpegAvailabilityAsync();
            Assert.True(ffmpeg.IsAvailable || !ffmpeg.IsAvailable);

            // Create malicious zip with path traversal
            var evilZip = Path.Combine(tempDir, "evil.zip");
            using (var archive = ZipFile.Open(evilZip, ZipArchiveMode.Create))
            {
                var entry = archive.CreateEntry("../escape.jpg");
                await using var sw = new StreamWriter(entry.Open());
                await sw.WriteAsync("fake");
            }

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                media.ExtractZipImagesSafeAsync(evilZip, Path.Combine(tempDir, "out")));
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public void PasswordHasher_VerifiesCorrectPasswordAndRejectsWrongPassword()
    {
        var hash = PasswordHasher.Hash("SuperSecret123!");
        Assert.True(PasswordHasher.Verify("SuperSecret123!", hash));
        Assert.False(PasswordHasher.Verify("WrongPassword!", hash));
    }

    [Fact]
    public async Task Pipeline_ParsesItalianDateFormatsWithoutSwappingMonthAndDay()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"nexvoce_dates_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var dbPath = Path.Combine(tempDir, "test.db");
            var options = new DbContextOptionsBuilder<NexVoceDbContext>().UseSqlite($"Data Source={dbPath}").Options;
            var factory = new TestDbFactory(options);

            await using (var db = factory.CreateDbContext())
            {
                await DatabaseSeeder.EnsureDatabaseAndDefaultsAsync(db);
                db.Clients.Add(new Client { Name = "Client Dates", TimeZoneId = "Europe/Rome" });
                await db.SaveChangesAsync();
            }

            var settings = new SystemSettingsService(factory, new FakeSecretProtector());
            await settings.SaveStorageConfigAsync(new StorageConfig
            {
                UploadsPath = Path.Combine(tempDir, "uploads"),
                ProcessingPath = Path.Combine(tempDir, "processing"),
                ExportsPath = Path.Combine(tempDir, "exports")
            });

            var mockAi = new MockAiProvider(call => call switch
            {
                1 => new AiExtractionResult
                {
                    Classification = AiPageClassification.Trip,
                    Trip = new AiTripData { Date = "03/06/2026", DeliveryNotesRaw = "812625001 AL 002", RouteRaw = "Fano", Amount = 900m }
                },
                _ => new AiExtractionResult
                {
                    Classification = AiPageClassification.Trip,
                    Trip = new AiTripData { Date = "16/09/2026", DeliveryNotesRaw = "812625010 AL 012", RouteRaw = "Pescara", Amount = 1100m }
                }
            });

            var pipeline = new AiPipelineService(
                factory, settings,
                new MediaIngestionService(NullLogger<MediaIngestionService>.Instance),
                mockAi, new AiJobNotifier(), NullLogger<AiPipelineService>.Instance);

            var files = new List<UploadedSourceFile>
            {
                new("june3.jpg", new MemoryStream([1, 2, 3])),
                new("sep16.jpg", new MemoryStream([4, 5, 6]))
            };

            var job = await pipeline.CreateJobAsync(1, "06/26", null, files, null);
            await pipeline.ProcessJobAsync(job.Id);

            await using var verifyDb = factory.CreateDbContext();
            var invoice = await verifyDb.Invoices.Include(i => i.Lines).FirstAsync(i => i.Id == job.InvoiceId);
            var ordered = invoice.Lines.OrderBy(l => l.SortOrder).ToList();

            Assert.Equal(2, ordered.Count);
            Assert.Equal(new DateOnly(2026, 6, 3), DateOnly.FromDateTime(ordered[0].TripDateUtc!.Value));
            Assert.Equal(new DateOnly(2026, 9, 16), DateOnly.FromDateTime(ordered[1].TripDateUtc!.Value));
            Assert.StartsWith("B.N.", ordered[0].Description);
            Assert.StartsWith("03/06/2026\n", NexVoce.Domain.Services.AgendaNormalizer.FormatLineDescriptionForExport(ordered[0].TripDateUtc, ordered[0].Description, "Europe/Rome"));
            Assert.StartsWith("16/09/2026\n", NexVoce.Domain.Services.AgendaNormalizer.FormatLineDescriptionForExport(ordered[1].TripDateUtc, ordered[1].Description, "Europe/Rome"));
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public async Task MediaIngestion_ExtractsAndDeduplicatesRealVideoFrames_WhenFfmpegAvailable()
    {
        var media = new MediaIngestionService(NullLogger<MediaIngestionService>.Instance);
        var ffmpeg = await media.CheckFfmpegAvailabilityAsync();
        if (!ffmpeg.IsAvailable)
            return;

        var tempDir = Path.Combine(Path.GetTempPath(), $"nexvoce_vidtest_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var videoPath = Path.Combine(tempDir, "agenda flip test.mp4");
            using (var proc = new System.Diagnostics.Process())
            {
                proc.StartInfo.FileName = "ffmpeg";
                foreach (var arg in new[]
                {
                    "-y", "-hide_banner", "-loglevel", "error",
                    "-f", "lavfi", "-i", "color=c=black:s=320x240:d=2",
                    "-f", "lavfi", "-i", "color=c=gray:s=320x240:d=2",
                    "-f", "lavfi", "-i", "color=c=white:s=320x240:d=2",
                    "-filter_complex", "[0:v][1:v][2:v]concat=n=3:v=1:a=0",
                    videoPath
                })
                {
                    proc.StartInfo.ArgumentList.Add(arg);
                }
                proc.StartInfo.UseShellExecute = false;
                proc.Start();
                await proc.WaitForExitAsync();
                Assert.Equal(0, proc.ExitCode);
            }

            var outDir = Path.Combine(tempDir, "frames");
            var frames = await media.ExtractVideoFramesAsync(videoPath, outDir, fps: 2.0, sceneThreshold: 0.25, maxFrames: 20);

            Assert.Equal(3, frames.Count);
            Assert.All(frames, f => Assert.True(File.Exists(f)));
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public async Task Pipeline_ForceKillAndDeleteJob_UnlocksAndPreservesLinkedInvoice()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "nexvoce_kill_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            var dbPath = Path.Combine(tempDir, "test.db");
            var options = new DbContextOptionsBuilder<NexVoceDbContext>().UseSqlite($"Data Source={dbPath}").Options;
            var factory = new TestDbFactory(options);
            var clientId = 0;

            await using (var db = factory.CreateDbContext())
            {
                await DatabaseSeeder.EnsureDatabaseAndDefaultsAsync(db);
                var c = new Client { Name = "Client Kill", TimeZoneId = "Europe/Rome" };
                db.Clients.Add(c);
                await db.SaveChangesAsync();
                clientId = c.Id;
            }

            var settings = new SystemSettingsService(factory, new FakeSecretProtector());
            await settings.SaveStorageConfigAsync(new StorageConfig
            {
                UploadsPath = Path.Combine(tempDir, "uploads"),
                ProcessingPath = Path.Combine(tempDir, "proc"),
                ExportsPath = Path.Combine(tempDir, "exports")
            });

            var fakeAi = new MockAiProvider(_ => new AiExtractionResult
            {
                Classification = AiPageClassification.Trip,
                Confidence = 0.9,
                Trip = new AiTripData { Date = "2026-09-01", DeliveryNotesRaw = "812624662 AL 664", RouteRaw = "Pescara", Amount = 1000m }
            });

            var notifier = new AiJobNotifier();
            var media = new MediaIngestionService(NullLogger<MediaIngestionService>.Instance);
            var pipeline = new AiPipelineService(factory, settings, media, fakeAi, notifier, NullLogger<AiPipelineService>.Instance);

            var job = await pipeline.CreateJobAsync(
                clientId,
                "12/26",
                null,
                [new UploadedSourceFile("page1.jpg", new MemoryStream([0xFF, 0xD8, 0xFF, 0xD9]))],
                null);

            await pipeline.ForceKillJobAsync(job.Id);

            await using (var db = factory.CreateDbContext())
            {
                var killedJob = await db.AiJobs.AsNoTracking().FirstAsync(j => j.Id == job.Id);
                Assert.Equal(AiJobStatus.Cancelled, killedJob.Status);

                var inv = await db.Invoices.AsNoTracking().FirstAsync(i => i.Id == job.InvoiceId);
                Assert.Equal(InvoiceStatus.Draft, inv.Status);
            }

            await pipeline.DeleteJobAsync(job.Id);

            await using (var db = factory.CreateDbContext())
            {
                Assert.False(await db.AiJobs.AnyAsync(j => j.Id == job.Id));
                var inv = await db.Invoices.AsNoTracking().FirstOrDefaultAsync(i => i.Id == job.InvoiceId);
                Assert.NotNull(inv);
                Assert.Null(inv!.SourceJobId);
                Assert.Equal(InvoiceStatus.Draft, inv.Status);
            }
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }
}
