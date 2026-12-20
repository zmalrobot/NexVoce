using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NexVoce.Domain.Enums;
using NexVoce.Infrastructure.Data;

namespace NexVoce.Infrastructure.Ai;

public class AiProcessingBackgroundService(
    IServiceScopeFactory scopeFactory,
    AiJobNotifier notifier,
    ILogger<AiProcessingBackgroundService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Recover any interrupted jobs from SQLite on startup
        await RecoverInterruptedJobsAsync(stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var delayCts = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                delayCts.CancelAfter(TimeSpan.FromSeconds(5));

                try
                {
                    var jobId = await notifier.Reader.ReadAsync(delayCts.Token);
                    await RunJobInScopeAsync(jobId, stoppingToken);
                }
                catch (OperationCanceledException) when (!stoppingToken.IsCancellationRequested)
                {
                    // Periodic sweep for any pending jobs in SQLite
                    await SweepPendingJobsAsync(stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Unhandled error in AI background worker loop.");
                await Task.Delay(TimeSpan.FromSeconds(3), stoppingToken);
            }
        }
    }

    public async Task RecoverInterruptedJobsAsync(CancellationToken ct)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var dbFactory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<NexVoceDbContext>>();
            await using var db = await dbFactory.CreateDbContextAsync(ct);

            var interruptedJobs = await db.AiJobs
                .Include(j => j.Items)
                .Where(j => j.Status == AiJobStatus.Processing || j.Status == AiJobStatus.ExtractingFrames || j.Status == AiJobStatus.Pending)
                .ToListAsync(ct);

            foreach (var job in interruptedJobs)
            {
                foreach (var item in job.Items.Where(i => i.Status == AiJobItemStatus.Processing))
                {
                    item.Status = AiJobItemStatus.Pending;
                }
                job.Status = AiJobStatus.Pending;
            }

            if (interruptedJobs.Count > 0)
            {
                await db.SaveChangesAsync(ct);
                logger.LogInformation("Recovered {Count} interrupted AI jobs on startup.", interruptedJobs.Count);
                foreach (var job in interruptedJobs)
                    notifier.EnqueueJob(job.Id);
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not recover interrupted AI jobs on startup.");
        }
    }

    private async Task SweepPendingJobsAsync(CancellationToken ct)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var dbFactory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<NexVoceDbContext>>();
        await using var db = await dbFactory.CreateDbContextAsync(ct);

        var pendingIds = await db.AiJobs.AsNoTracking()
            .Where(j => j.Status == AiJobStatus.Pending)
            .OrderBy(j => j.CreatedAtUtc)
            .Select(j => j.Id)
            .ToListAsync(ct);

        foreach (var id in pendingIds)
        {
            await RunJobInScopeAsync(id, ct);
        }
    }

    private async Task RunJobInScopeAsync(int jobId, CancellationToken ct)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var pipeline = scope.ServiceProvider.GetRequiredService<IAiPipelineService>();
        await pipeline.ProcessJobAsync(jobId, ct);
    }
}
