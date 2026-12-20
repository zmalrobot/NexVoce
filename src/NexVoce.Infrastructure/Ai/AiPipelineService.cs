using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NexVoce.Domain.Contracts;
using NexVoce.Domain.Entities;
using NexVoce.Domain.Enums;
using NexVoce.Domain.Services;
using NexVoce.Infrastructure.Data;
using NexVoce.Infrastructure.Media;
using NexVoce.Infrastructure.Services;

namespace NexVoce.Infrastructure.Ai;

public record UploadedSourceFile(string FileName, Stream Content);

public interface IAiPipelineService
{
    Task<AiProcessingJob> CreateJobAsync(
        int clientId,
        string targetInvoiceNumber,
        string? targetOrderNumber,
        IReadOnlyList<UploadedSourceFile> files,
        int? createdByUserId,
        CancellationToken ct = default);

    Task RetryFailedItemsAsync(int jobId, CancellationToken ct = default);
    Task RequestGracefulStopAsync(int jobId, CancellationToken ct = default);
    Task ForceKillJobAsync(int jobId, CancellationToken ct = default);
    Task DeleteJobAsync(int jobId, CancellationToken ct = default);
    Task ProcessJobAsync(int jobId, CancellationToken ct = default);
}

public class AiPipelineService(
    IDbContextFactory<NexVoceDbContext> dbFactory,
    ISystemSettingsService settingsService,
    IMediaIngestionService mediaService,
    IAiProviderClient aiClient,
    AiJobNotifier notifier,
    ILogger<AiPipelineService> logger) : IAiPipelineService
{
    public async Task<AiProcessingJob> CreateJobAsync(
        int clientId,
        string targetInvoiceNumber,
        string? targetOrderNumber,
        IReadOnlyList<UploadedSourceFile> files,
        int? createdByUserId,
        CancellationToken ct = default)
    {
        var storage = await settingsService.GetStorageConfigAsync(ct);
        settingsService.EnsureStorageDirectories(storage);
        var aiConfig = await settingsService.GetAiConfigAsync(ct);

        var jobCode = $"AI-{DateTime.UtcNow:yyMMdd-HHmmss}-{Random.Shared.Next(100, 999)}";
        var jobUploadDir = Path.Combine(storage.UploadsPath, jobCode);
        var jobWorkDir = Path.Combine(storage.ProcessingPath, jobCode);
        Directory.CreateDirectory(jobUploadDir);
        Directory.CreateDirectory(jobWorkDir);

        var extractedImages = new List<(string OriginalName, string StoredPath)>();

        foreach (var file in files)
        {
            var safeName = Path.GetFileName(file.FileName);
            var ext = Path.GetExtension(safeName).ToLowerInvariant();
            var savedPath = Path.Combine(jobUploadDir, $"{Guid.NewGuid():N}_{safeName}");

            await using (var fs = File.Create(savedPath))
            {
                await file.Content.CopyToAsync(fs, ct);
            }

            if (mediaService.IsImageExtension(ext))
            {
                extractedImages.Add((safeName, savedPath));
            }
            else if (ext == ".zip")
            {
                var zipOut = Path.Combine(jobWorkDir, $"zip_{Guid.NewGuid():N}");
                var imgs = await mediaService.ExtractZipImagesSafeAsync(savedPath, zipOut, ct);
                foreach (var img in imgs)
                    extractedImages.Add((Path.GetFileName(img), img));
            }
            else if (mediaService.IsVideoExtension(ext))
            {
                var vidOut = Path.Combine(jobWorkDir, $"vid_{Guid.NewGuid():N}");
                var frames = await mediaService.ExtractVideoFramesAsync(
                    savedPath,
                    vidOut,
                    aiConfig.VideoFps,
                    aiConfig.VideoSceneThreshold,
                    aiConfig.VideoMaxFrames,
                    ct);
                foreach (var frame in frames)
                    extractedImages.Add(($"{safeName}#{Path.GetFileName(frame)}", frame));
            }
        }

        if (extractedImages.Count == 0)
            throw new InvalidOperationException("Nessuna immagine valida trovata nei file caricati.");

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var client = await db.Clients.AsNoTracking().FirstOrDefaultAsync(c => c.Id == clientId, ct)
            ?? throw new InvalidOperationException("Cliente non trovato.");
        var company = await db.CompanyProfiles.AsNoTracking().FirstOrDefaultAsync(ct);

        var invoice = new Invoice
        {
            InvoiceNumber = targetInvoiceNumber.Trim(),
            OrderNumber = string.IsNullOrWhiteSpace(targetOrderNumber) ? client.DefaultOrderNumber : targetOrderNumber.Trim(),
            ClientId = clientId,
            IssueDateUtc = DateTime.UtcNow,
            DueDateUtc = DateTime.UtcNow.AddDays(30),
            Status = InvoiceStatus.Processing,
            IsAiProcessed = true,
            IsCourtesyCopy = true,
            CurrencyCode = client.DefaultCurrencyCode,
            DiscountPercent = client.DefaultDiscountPercent ?? company?.DefaultDiscountPercent ?? 2m,
            VatRatePercent = company?.DefaultVatRate ?? 22m,
            PaymentMethodCode = company?.PaymentMethodCode ?? "MP05",
            PaymentMethodDescription = company?.PaymentMethodDescription ?? "Bonifico bancario",
            Iban = company?.Iban,
            CreatedByUserId = createdByUserId,
            CreatedAtUtc = DateTime.UtcNow,
            UpdatedAtUtc = DateTime.UtcNow
        };
        db.Invoices.Add(invoice);
        await db.SaveChangesAsync(ct);

        var job = new AiProcessingJob
        {
            JobCode = jobCode,
            ClientId = clientId,
            InvoiceId = invoice.Id,
            TargetInvoiceNumber = invoice.InvoiceNumber,
            TargetOrderNumber = invoice.OrderNumber,
            ProviderType = aiConfig.ProviderType,
            ModelName = aiConfig.ActiveModel,
            Status = AiJobStatus.Pending,
            TotalItems = extractedImages.Count,
            ThumbnailPath = extractedImages[0].StoredPath,
            CreatedByUserId = createdByUserId,
            CreatedAtUtc = DateTime.UtcNow
        };

        var order = 1;
        foreach (var (orig, path) in extractedImages)
        {
            job.Items.Add(new AiProcessingJobItem
            {
                SortOrder = order++,
                OriginalFileName = orig,
                StoredFilePath = path,
                MimeType = mediaService.GetMimeType(path),
                Status = AiJobItemStatus.Pending,
                CreatedAtUtc = DateTime.UtcNow
            });
        }

        db.AiJobs.Add(job);
        await db.SaveChangesAsync(ct);

        invoice.SourceJobId = job.Id;
        await db.SaveChangesAsync(ct);

        notifier.EnqueueJob(job.Id);
        return job;
    }

    public async Task RetryFailedItemsAsync(int jobId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var job = await db.AiJobs.Include(j => j.Items).FirstOrDefaultAsync(j => j.Id == jobId, ct);
        if (job is null) return;

        var resetCount = 0;
        foreach (var item in job.Items.Where(i => i.Status == AiJobItemStatus.Failed))
        {
            item.Status = AiJobItemStatus.Pending;
            item.ErrorMessage = null;
            resetCount++;
        }

        if (resetCount == 0) return;

        job.Status = AiJobStatus.Pending;
        job.ErrorMessage = null;
        job.FailedItems = 0;
        job.CompletedAtUtc = null;
        await db.SaveChangesAsync(ct);

        notifier.EnqueueJob(jobId);
    }

    public async Task RequestGracefulStopAsync(int jobId, CancellationToken ct = default)
    {
        notifier.RequestGracefulStop(jobId);

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var job = await db.AiJobs.Include(j => j.Items).FirstOrDefaultAsync(j => j.Id == jobId, ct);
        if (job is null) return;

        // If still queued (not started yet), cancel immediately and unlock invoice
        if (job.Status is AiJobStatus.Pending or AiJobStatus.ExtractingFrames)
        {
            job.Status = AiJobStatus.Cancelled;
            job.ErrorMessage = "Terminato dall'utente prima dell'avvio.";
            job.CompletedAtUtc = DateTime.UtcNow;
            foreach (var item in job.Items.Where(i => i.Status == AiJobItemStatus.Pending))
            {
                item.Status = AiJobItemStatus.Skipped;
                item.ErrorMessage = "Interrotto dall'utente";
            }
            await db.SaveChangesAsync(ct);
            await FinalizeJobAndInvoiceAsync(jobId, isCancelled: true, forceKilled: false, ct);
            notifier.NotifyJobUpdated(jobId);
        }
        else
        {
            notifier.NotifyJobUpdated(jobId);
        }
    }

    public async Task ForceKillJobAsync(int jobId, CancellationToken ct = default)
    {
        notifier.RequestForceKill(jobId);

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var job = await db.AiJobs.Include(j => j.Items).FirstOrDefaultAsync(j => j.Id == jobId, ct);
        if (job is null) return;

        if (job.Status is AiJobStatus.Pending or AiJobStatus.ExtractingFrames or AiJobStatus.Processing)
        {
            job.Status = AiJobStatus.Cancelled;
            job.ErrorMessage = "Terminato forzatamente (Kill).";
            job.CompletedAtUtc = DateTime.UtcNow;
            foreach (var item in job.Items.Where(i => i.Status is AiJobItemStatus.Pending or AiJobItemStatus.Processing))
            {
                item.Status = AiJobItemStatus.Failed;
                item.ErrorMessage = "Terminato forzatamente (Kill)";
                item.ProcessedAtUtc = DateTime.UtcNow;
            }
            await db.SaveChangesAsync(ct);
            await FinalizeJobAndInvoiceAsync(jobId, isCancelled: true, forceKilled: true, ct);
            notifier.NotifyJobUpdated(jobId);
        }
    }

    public async Task DeleteJobAsync(int jobId, CancellationToken ct = default)
    {
        string? jobCode = null;
        int? linkedInvoiceId = null;
        bool wasRunning = false;

        await using (var db = await dbFactory.CreateDbContextAsync(ct))
        {
            var job = await db.AiJobs.AsNoTracking().FirstOrDefaultAsync(j => j.Id == jobId, ct);
            if (job is null) return;
            jobCode = job.JobCode;
            linkedInvoiceId = job.InvoiceId;
            wasRunning = job.Status is AiJobStatus.Pending or AiJobStatus.ExtractingFrames or AiJobStatus.Processing;
        }

        if (wasRunning)
        {
            await ForceKillJobAsync(jobId, ct);
        }

        await using (var db = await dbFactory.CreateDbContextAsync(ct))
        {
            if (linkedInvoiceId.HasValue)
            {
                var inv = await db.Invoices.FirstOrDefaultAsync(i => i.Id == linkedInvoiceId.Value, ct);
                if (inv is not null)
                {
                    if (inv.SourceJobId == jobId)
                        inv.SourceJobId = null;
                    if (inv.Status == InvoiceStatus.Processing)
                        inv.Status = InvoiceStatus.Draft;
                    inv.UpdatedAtUtc = DateTime.UtcNow;
                }
            }

            var job = await db.AiJobs.Include(j => j.Items).FirstOrDefaultAsync(j => j.Id == jobId, ct);
            if (job is not null)
            {
                db.AiJobs.Remove(job);
            }

            await db.SaveChangesAsync(ct);
        }

        // Best-effort cleanup of temporary processing folder only (keep uploads/ so invoice line source previews stay intact)
        if (!string.IsNullOrWhiteSpace(jobCode))
        {
            try
            {
                var storage = await settingsService.GetStorageConfigAsync(ct);
                var procDir = Path.Combine(storage.ProcessingPath, jobCode);
                if (Directory.Exists(procDir))
                    Directory.Delete(procDir, recursive: true);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Unable to clean up processing directory for deleted job {JobCode}", jobCode);
            }
        }

        notifier.NotifyJobUpdated(jobId);
    }

    public async Task ProcessJobAsync(int jobId, CancellationToken ct = default)
    {
        var aiConfig = await settingsService.GetAiConfigAsync(ct);

        List<int> pendingItemIds;
        await using (var db = await dbFactory.CreateDbContextAsync(ct))
        {
            var job = await db.AiJobs.Include(j => j.Items).FirstOrDefaultAsync(j => j.Id == jobId, ct);
            if (job is null || job.Status is AiJobStatus.Completed or AiJobStatus.Cancelled)
                return;

            job.Status = AiJobStatus.Processing;
            job.StartedAtUtc ??= DateTime.UtcNow;
            await db.SaveChangesAsync(ct);

            pendingItemIds = job.Items
                .Where(i => i.Status == AiJobItemStatus.Pending)
                .OrderBy(i => i.SortOrder)
                .Select(i => i.Id)
                .ToList();
        }

        notifier.NotifyJobUpdated(jobId);

        var ctrl = notifier.RegisterRunningJob(jobId, ct);
        try
        {
            using var semaphore = new SemaphoreSlim(Math.Clamp(aiConfig.ActiveMaxConcurrency, 1, 10));
            var tasks = pendingItemIds.Select(async itemId =>
            {
                try
                {
                    await semaphore.WaitAsync(ctrl.Token);
                }
                catch (OperationCanceledException)
                {
                    return;
                }

                try
                {
                    if (ctrl.GracefulStopRequested || ctrl.Token.IsCancellationRequested)
                        return;

                    await ProcessSingleItemAsync(jobId, itemId, aiConfig, ctrl.Token);
                }
                finally
                {
                    semaphore.Release();
                }
            });

            await Task.WhenAll(tasks);

            // If graceful stop or force kill was requested, mark remaining pending items cleanly
            if (ctrl.GracefulStopRequested || ctrl.ForceKilled)
            {
                await using var db = await dbFactory.CreateDbContextAsync(CancellationToken.None);
                var job = await db.AiJobs.Include(j => j.Items).FirstOrDefaultAsync(j => j.Id == jobId, CancellationToken.None);
                if (job is not null)
                {
                    foreach (var item in job.Items.Where(i => i.Status == AiJobItemStatus.Pending || (ctrl.ForceKilled && i.Status == AiJobItemStatus.Processing)))
                    {
                        item.Status = ctrl.ForceKilled ? AiJobItemStatus.Failed : AiJobItemStatus.Skipped;
                        item.ErrorMessage = ctrl.ForceKilled ? "Terminato forzatamente (Kill)" : "Interrotto dall'utente";
                        item.ProcessedAtUtc = DateTime.UtcNow;
                    }
                    await db.SaveChangesAsync(CancellationToken.None);
                }
            }

            await FinalizeJobAndInvoiceAsync(
                jobId,
                isCancelled: ctrl.GracefulStopRequested || ctrl.ForceKilled,
                forceKilled: ctrl.ForceKilled,
                CancellationToken.None);
            notifier.NotifyJobUpdated(jobId);
        }
        finally
        {
            notifier.UnregisterRunningJob(jobId, ctrl);
        }
    }

    private async Task ProcessSingleItemAsync(int jobId, int itemId, AiProviderConfig aiConfig, CancellationToken ct)
    {
        string filePath;
        string mimeType;

        await using (var db = await dbFactory.CreateDbContextAsync(ct))
        {
            var item = await db.AiJobItems.FirstOrDefaultAsync(i => i.Id == itemId, ct);
            if (item is null) return;
            item.Status = AiJobItemStatus.Processing;
            filePath = item.StoredFilePath;
            mimeType = item.MimeType;
            await db.SaveChangesAsync(ct);
        }

        try
        {
            if (!File.Exists(filePath))
                throw new FileNotFoundException("File sorgente non trovato su disco.", filePath);

            var bytes = await File.ReadAllBytesAsync(filePath, ct);
            var extraction = await aiClient.AnalyzeAgendaImageAsync(aiConfig, bytes, mimeType, ct);

            await using var db = await dbFactory.CreateDbContextAsync(ct);
            var item = await db.AiJobItems.FirstOrDefaultAsync(i => i.Id == itemId, ct);
            if (item is null) return;

            item.Classification = extraction.Classification;
            item.RawAiResponse = extraction.RawResponse;
            item.ExtractedJson = JsonSerializer.Serialize(extraction);
            item.ErrorMessage = null;
            item.ProcessedAtUtc = DateTime.UtcNow;
            item.Status = extraction.Classification == AiPageClassification.Ignore
                ? AiJobItemStatus.Skipped
                : AiJobItemStatus.Completed;

            await db.SaveChangesAsync(ct);
        }
        catch (OperationCanceledException)
        {
            await using var db = await dbFactory.CreateDbContextAsync(CancellationToken.None);
            var item = await db.AiJobItems.FirstOrDefaultAsync(i => i.Id == itemId, CancellationToken.None);
            if (item is not null)
            {
                item.Status = AiJobItemStatus.Failed;
                item.ErrorMessage = "Terminato forzatamente (Kill)";
                item.ProcessedAtUtc = DateTime.UtcNow;
                await db.SaveChangesAsync(CancellationToken.None);
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "AI item {ItemId} failed for job {JobId}", itemId, jobId);
            await using var db = await dbFactory.CreateDbContextAsync(ct);
            var item = await db.AiJobItems.FirstOrDefaultAsync(i => i.Id == itemId, ct);
            if (item is not null)
            {
                item.Status = AiJobItemStatus.Failed;
                item.RetryCount++;
                item.ErrorMessage = ex.Message;
                item.ProcessedAtUtc = DateTime.UtcNow;
                await db.SaveChangesAsync(ct);
            }
        }

        await RefreshJobCountersAsync(jobId, ct);
        notifier.NotifyJobUpdated(jobId);
    }

    private async Task RefreshJobCountersAsync(int jobId, CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var job = await db.AiJobs.Include(j => j.Items).FirstOrDefaultAsync(j => j.Id == jobId, ct);
        if (job is null) return;

        job.TotalItems = job.Items.Count;
        job.ProcessedItems = job.Items.Count(i => i.Status is AiJobItemStatus.Completed or AiJobItemStatus.Skipped or AiJobItemStatus.Failed);
        job.FailedItems = job.Items.Count(i => i.Status == AiJobItemStatus.Failed);
        job.IgnoredItems = job.Items.Count(i => i.Status == AiJobItemStatus.Skipped);
        await db.SaveChangesAsync(ct);
    }

    private async Task FinalizeJobAndInvoiceAsync(int jobId, bool isCancelled, bool forceKilled, CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var job = await db.AiJobs
            .Include(j => j.Items)
            .FirstOrDefaultAsync(j => j.Id == jobId, ct);
        if (job is null) return;

        job.TotalItems = job.Items.Count;
        job.ProcessedItems = job.Items.Count(i => i.Status is AiJobItemStatus.Completed or AiJobItemStatus.Skipped or AiJobItemStatus.Failed);
        job.FailedItems = job.Items.Count(i => i.Status == AiJobItemStatus.Failed);
        job.IgnoredItems = job.Items.Count(i => i.Status == AiJobItemStatus.Skipped);
        job.CompletedAtUtc = DateTime.UtcNow;
        if (isCancelled || job.Status == AiJobStatus.Cancelled)
        {
            job.Status = AiJobStatus.Cancelled;
            job.ErrorMessage ??= forceKilled ? "Terminato forzatamente (Kill)." : "Terminato dall'utente.";
        }
        else
        {
            job.Status = job.FailedItems > 0
                ? (job.FailedItems == job.TotalItems ? AiJobStatus.Failed : AiJobStatus.CompletedWithErrors)
                : AiJobStatus.Completed;
        }

        if (job.InvoiceId.HasValue)
        {
            var invoice = await db.Invoices
                .Include(i => i.Lines)
                .FirstOrDefaultAsync(i => i.Id == job.InvoiceId.Value, ct);

            if (invoice is not null)
            {
                var existingJobItemIds = invoice.Lines
                    .Where(l => l.SourceJobItemId.HasValue)
                    .Select(l => l.SourceJobItemId!.Value)
                    .ToHashSet();

                foreach (var item in job.Items.Where(i => i.Status == AiJobItemStatus.Completed && !string.IsNullOrWhiteSpace(i.ExtractedJson)).OrderBy(i => i.SortOrder))
                {
                    var extraction = JsonSerializer.Deserialize<AiExtractionResult>(item.ExtractedJson!);
                    if (extraction is null) continue;

                    if (extraction.MonthlySummary is not null)
                    {
                        if (extraction.MonthlySummary.TripCount.HasValue)
                            invoice.MonthlySummaryExpectedCount = extraction.MonthlySummary.TripCount;
                        if (extraction.MonthlySummary.TotalSubtotal.HasValue)
                            invoice.MonthlySummaryExpectedSubtotal = extraction.MonthlySummary.TotalSubtotal;
                    }

                    if (extraction.Trip is not null && !existingJobItemIds.Contains(item.Id))
                    {
                        var tripDate = ParseTripDate(extraction.Trip.Date);

                        var expandedBn = AgendaNormalizer.ExpandDeliveryNotes(extraction.Trip.DeliveryNotesRaw);
                        var normalizedRoute = AgendaNormalizer.NormalizeRoute(extraction.Trip.RouteRaw);
                        var desc = AgendaNormalizer.BuildTripBodyDescription(extraction.Trip.DeliveryNotesRaw, extraction.Trip.RouteRaw);
                        var price = extraction.Trip.Amount ?? 0m;

                        invoice.Lines.Add(new InvoiceLine
                        {
                            SortOrder = invoice.Lines.Count + 1,
                            ItemName = "Km",
                            Description = desc,
                            Quantity = 1m,
                            Unit = "Km",
                            UnitPrice = price,
                            LineTotal = price,
                            TripDateUtc = DateTime.SpecifyKind(tripDate.ToDateTime(new TimeOnly(12, 0)), DateTimeKind.Utc),
                            DeliveryNotesRaw = extraction.Trip.DeliveryNotesRaw,
                            DeliveryNotesExpanded = expandedBn,
                            RouteText = normalizedRoute,
                            SourceImagePath = item.StoredFilePath,
                            SourceJobItemId = item.Id,
                            AiConfidence = extraction.Confidence,
                            AiNotes = extraction.Notes
                        });
                    }
                }

                // Re-order lines chronologically by TripDateUtc
                var ordered = invoice.Lines.OrderBy(l => l.TripDateUtc ?? DateTime.MaxValue).ThenBy(l => l.Id).ToList();
                for (var i = 0; i < ordered.Count; i++)
                    ordered[i].SortOrder = i + 1;

                InvoiceCalculator.Calculate(invoice);

                // Cross-check against monthly summary if extracted
                var warnings = new List<string>();
                if (invoice.MonthlySummaryExpectedCount.HasValue && invoice.MonthlySummaryExpectedCount.Value != invoice.Lines.Count)
                {
                    warnings.Add($"Numero viaggi estratti ({invoice.Lines.Count}) diverso dal riepilogo mensile ({invoice.MonthlySummaryExpectedCount.Value}).");
                }
                if (invoice.MonthlySummaryExpectedSubtotal.HasValue &&
                    Math.Abs(invoice.MonthlySummaryExpectedSubtotal.Value - invoice.Subtotal) > 0.01m)
                {
                    warnings.Add($"Subtotale estratto (€{invoice.Subtotal:N2}) diverso dal riepilogo mensile (€{invoice.MonthlySummaryExpectedSubtotal.Value:N2}).");
                }
                invoice.MonthlySummaryWarning = warnings.Count > 0 ? string.Join(" ", warnings) : null;

                invoice.Status = InvoiceStatus.Draft;
                invoice.IsAiProcessed = true;
                invoice.UpdatedAtUtc = DateTime.UtcNow;
            }
        }

        await db.SaveChangesAsync(ct);

        notifier.NotifyJobCompleted(new AiJobCompletedEvent(
            job.Id,
            job.JobCode,
            job.InvoiceId,
            job.TargetInvoiceNumber,
            job.Status,
            job.FailedItems));
    }

    internal static DateOnly ParseTripDate(string? rawDate)
    {
        if (!string.IsNullOrWhiteSpace(rawDate))
        {
            var trimmed = rawDate.Trim();
            string[] formats = ["yyyy-MM-dd", "dd/MM/yyyy", "d/M/yyyy", "dd-MM-yyyy", "dd.MM.yyyy", "yyyy/MM/dd"];
            if (DateOnly.TryParseExact(trimmed, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var exact))
                return exact;
        }
        return DateOnly.FromDateTime(DateTime.UtcNow);
    }
}
