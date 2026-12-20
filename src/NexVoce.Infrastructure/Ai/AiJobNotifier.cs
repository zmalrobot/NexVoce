using System.Collections.Concurrent;
using System.Threading.Channels;
using NexVoce.Domain.Enums;

namespace NexVoce.Infrastructure.Ai;

public record AiJobCompletedEvent(
    int JobId,
    string JobCode,
    int? InvoiceId,
    string InvoiceNumber,
    AiJobStatus Status,
    int FailedItems);

public sealed class JobRuntimeControl : IDisposable
{
    public CancellationTokenSource ForceCts { get; } = new();
    public CancellationTokenSource LinkedCts { get; }
    private volatile bool _gracefulStopRequested;
    private volatile bool _forceKilled;

    public bool GracefulStopRequested => _gracefulStopRequested;
    public bool ForceKilled => _forceKilled;
    public CancellationToken Token => LinkedCts.Token;

    public JobRuntimeControl(CancellationToken hostCt)
    {
        LinkedCts = CancellationTokenSource.CreateLinkedTokenSource(hostCt, ForceCts.Token);
    }

    public void RequestGracefulStop() => _gracefulStopRequested = true;

    public void RequestForceKill()
    {
        _gracefulStopRequested = true;
        _forceKilled = true;
        try { ForceCts.Cancel(); } catch (ObjectDisposedException) { }
    }

    public void Dispose()
    {
        LinkedCts.Dispose();
        ForceCts.Dispose();
    }
}

public class AiJobNotifier
{
    private readonly Channel<int> _queue = Channel.CreateUnbounded<int>();
    private readonly ConcurrentDictionary<int, JobRuntimeControl> _runningJobs = new();
    private readonly ConcurrentDictionary<int, byte> _pendingGracefulStops = new();
    private readonly ConcurrentDictionary<int, byte> _pendingForceKills = new();

    public event Action<int>? OnJobUpdated;
    public event Action<AiJobCompletedEvent>? OnJobCompleted;

    public void EnqueueJob(int jobId)
    {
        _pendingGracefulStops.TryRemove(jobId, out _);
        _pendingForceKills.TryRemove(jobId, out _);
        _queue.Writer.TryWrite(jobId);
        NotifyJobUpdated(jobId);
    }

    public JobRuntimeControl RegisterRunningJob(int jobId, CancellationToken hostCt)
    {
        var ctrl = new JobRuntimeControl(hostCt);
        if (_pendingGracefulStops.TryRemove(jobId, out _))
            ctrl.RequestGracefulStop();
        if (_pendingForceKills.TryRemove(jobId, out _))
            ctrl.RequestForceKill();

        _runningJobs[jobId] = ctrl;
        return ctrl;
    }

    public void UnregisterRunningJob(int jobId, JobRuntimeControl ctrl)
    {
        if (_runningJobs.TryGetValue(jobId, out var current) && ReferenceEquals(current, ctrl))
        {
            _runningJobs.TryRemove(jobId, out _);
        }
        ctrl.Dispose();
    }

    public void RequestGracefulStop(int jobId)
    {
        if (_runningJobs.TryGetValue(jobId, out var ctrl))
            ctrl.RequestGracefulStop();
        else
            _pendingGracefulStops[jobId] = 1;
    }

    public void RequestForceKill(int jobId)
    {
        if (_runningJobs.TryGetValue(jobId, out var ctrl))
            ctrl.RequestForceKill();
        else
            _pendingForceKills[jobId] = 1;
    }

    public void NotifyJobUpdated(int jobId)
    {
        OnJobUpdated?.Invoke(jobId);
    }

    public void NotifyJobCompleted(AiJobCompletedEvent evt)
    {
        OnJobCompleted?.Invoke(evt);
    }

    public ChannelReader<int> Reader => _queue.Reader;
}
