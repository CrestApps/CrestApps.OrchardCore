using System.Collections.Concurrent;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.ContactCenter.Core.Telemetry;
using CrestApps.OrchardCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using OrchardCore.BackgroundTasks;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.ContactCenter.Core.Services;

/// <summary>
/// Holds routing deadlines in process and runs each one on a fresh shell scope the moment it falls due.
/// </summary>
/// <remarks>
/// A tenant singleton. The work runs on a scope taken from the shell host, never on the scope that scheduled it:
/// that scope is usually a webhook or a request that has long been answered by the time the deadline arrives, and
/// anything attached to it is gone. The shell scope commits the session when the work returns and then runs the
/// work's after-commit tasks, which is what sends the realtime revocation to the agent's screens and dispatches any
/// provider command the work registered.
/// </remarks>
public sealed class ContactCenterDeadlineScheduler : IContactCenterDeadlineScheduler, IDisposable
{
    /// <summary>
    /// How long after its deadline a piece of work runs. The work re-reads the deadline against the tenant clock and
    /// does nothing while it has not passed, so running a hair late is what keeps a timer that fires a little early
    /// from having to be run twice.
    /// </summary>
    internal static readonly TimeSpan FireGrace = TimeSpan.FromMilliseconds(50);

    /// <summary>
    /// The shortest wait before work that asked to run again is run again, so work that keeps answering "now" cannot
    /// spin.
    /// </summary>
    internal static readonly TimeSpan MinimumRescheduleDelay = TimeSpan.FromSeconds(1);

    /// <summary>
    /// How far ahead a deadline is held. Anything further out is left to the sweeps, so a long wait does not pin a
    /// timer for its whole length.
    /// </summary>
    internal static readonly TimeSpan MaximumLeadTime = TimeSpan.FromHours(1);

    /// <summary>
    /// How many times in a row work that lost a write race to another transition is run again before it is left to
    /// the sweep.
    /// </summary>
    internal const int MaximumConflictRetries = 3;

    private readonly Lock _gate = new();
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<Task, byte> _running = new();
    private readonly CancellationTokenSource _disposed = new();
    private readonly IClock _clock;
    private readonly TimeProvider _timeProvider;
    private readonly Func<Func<IServiceProvider, Task>, Task> _runInScope;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="ContactCenterDeadlineScheduler"/> class.
    /// </summary>
    /// <param name="shellHost">The shell host, used to open a scope that outlives whatever scheduled the work.</param>
    /// <param name="shellSettings">The tenant the deadlines belong to.</param>
    /// <param name="httpContextAccessor">The accessor the work's background HTTP context is set on.</param>
    /// <param name="clock">The tenant clock deadlines are measured against.</param>
    /// <param name="timeProvider">The time the deadlines' timers run in.</param>
    /// <param name="logger">The logger.</param>
    public ContactCenterDeadlineScheduler(
        IShellHost shellHost,
        ShellSettings shellSettings,
        IHttpContextAccessor httpContextAccessor,
        IClock clock,
        TimeProvider timeProvider,
        ILogger<ContactCenterDeadlineScheduler> logger)
        : this(clock, timeProvider, work => RunInShellScopeAsync(shellHost, shellSettings, httpContextAccessor, work), logger)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ContactCenterDeadlineScheduler"/> class over an explicit timer
    /// source and scope, so a test can drive time and run the work against its own services.
    /// </summary>
    internal ContactCenterDeadlineScheduler(
        IClock clock,
        TimeProvider timeProvider,
        Func<Func<IServiceProvider, Task>, Task> runInScope,
        ILogger logger)
    {
        _clock = clock;
        _timeProvider = timeProvider;
        _runInScope = runInScope;
        _logger = logger;
    }

    /// <summary>
    /// Gets the number of deadlines currently held.
    /// </summary>
    internal int Count
    {
        get
        {
            lock (_gate)
            {
                return _entries.Count;
            }
        }
    }

    /// <inheritdoc/>
    public void Schedule(string key, DateTime dueUtc, Func<IServiceProvider, CancellationToken, Task<DateTime?>> work)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        ArgumentNullException.ThrowIfNull(work);

        TrySchedule(key, dueUtc, work, replaceExisting: true, minimumDelay: TimeSpan.Zero, conflictRetries: 0);
    }

    /// <inheritdoc/>
    public void Cancel(string key)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);

        Entry removed;

        lock (_gate)
        {
            if (!_entries.Remove(key, out removed))
            {
                return;
            }
        }

        removed.Timer.Dispose();
    }

    /// <summary>
    /// Waits for every piece of work that has started to finish, so a test can observe its outcome.
    /// </summary>
    internal async Task WhenIdleAsync()
    {
        while (!_running.IsEmpty)
        {
            await Task.WhenAll(_running.Keys);
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_disposed.IsCancellationRequested)
        {
            return;
        }

        _disposed.Cancel();

        Entry[] entries;

        lock (_gate)
        {
            entries = [.. _entries.Values];
            _entries.Clear();
        }

        foreach (var entry in entries)
        {
            entry.Timer.Dispose();
        }

        _disposed.Dispose();
    }

    private void TrySchedule(
        string key,
        DateTime dueUtc,
        Func<IServiceProvider, CancellationToken, Task<DateTime?>> work,
        bool replaceExisting,
        TimeSpan minimumDelay,
        int conflictRetries)
    {
        if (_disposed.IsCancellationRequested)
        {
            return;
        }

        var delay = dueUtc - _clock.UtcNow;

        if (delay > MaximumLeadTime)
        {
            // Too far out to be worth a timer: the sweep will reach it long before it matters.
            return;
        }

        delay += FireGrace;

        if (delay < minimumDelay)
        {
            delay = minimumDelay;
        }

        if (delay < TimeSpan.Zero)
        {
            delay = TimeSpan.Zero;
        }

        var entry = new Entry(work, conflictRetries, dueUtc);
        Entry replaced = null;

        lock (_gate)
        {
            if (_entries.TryGetValue(key, out var existing))
            {
                if (!replaceExisting)
                {
                    // Something scheduled this key afresh while the work ran; that deadline is the newer one.
                    return;
                }

                replaced = existing;
            }

            _entries[key] = entry;

            // Created under the gate so a timer that fires at once still finds its own entry. Created without the caller's
            // execution context: the work runs long after the webhook or request that scheduled it was answered, and a
            // timer that captured it carried that request's HTTP context holder, cleared by then, into the work.
            var suppressed = ExecutionContext.IsFlowSuppressed();
            var flowControl = suppressed ? default : ExecutionContext.SuppressFlow();

            try
            {
                entry.Timer = _timeProvider.CreateTimer(
                    static state => ((DeadlineState)state).Owner.OnDue((DeadlineState)state),
                    new DeadlineState(this, key, entry),
                    delay,
                    Timeout.InfiniteTimeSpan);
            }
            finally
            {
                if (!suppressed)
                {
                    flowControl.Undo();
                }
            }
        }

        replaced?.Timer.Dispose();
    }

    private void OnDue(DeadlineState state)
    {
        lock (_gate)
        {
            if (!_entries.TryGetValue(state.Key, out var current) || !ReferenceEquals(current, state.Entry))
            {
                // Cancelled or replaced after the timer had already started to fire.
                return;
            }

            _entries.Remove(state.Key);
        }

        // Null only for a timer source that fires from inside CreateTimer, before the timer was handed back.
        state.Entry.Timer?.Dispose();

        if (_disposed.IsCancellationRequested)
        {
            return;
        }

        var run = RunAsync(state.Key, state.Entry);
        _running.TryAdd(run, 0);
        _ = run.ContinueWith(
            static (completed, running) => ((ConcurrentDictionary<Task, byte>)running).TryRemove(completed, out _),
            _running,
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    private async Task RunAsync(string key, Entry entry)
    {
        var work = entry.Work;

        // Off the timer thread before anything else, so the timer queue is never held by a database round trip.
        await Task.Yield();

        ContactCenterDiagnostics.RecordDeadlineFired(key, _clock.UtcNow - entry.DueUtc);

        DateTime? next = null;

        try
        {
            var token = _disposed.Token;

            await _runInScope(async services => next = await work(services, token));
        }
        catch (OperationCanceledException) when (_disposed.IsCancellationRequested)
        {
            return;
        }
        catch (ObjectDisposedException) when (_disposed.IsCancellationRequested)
        {
            return;
        }
        catch (ConcurrencyException ex)
        {
            // Another transition saved one of the rows this work read -- a decline, an offer, a treatment pass on
            // another node -- between the read and the write. That is the compare-and-set doing its job, not a
            // failure: the work runs again on a fresh scope, which reads what the other transition did.
            if (entry.ConflictRetries >= MaximumConflictRetries)
            {
                ContactCenterDiagnostics.RecordDeadlineFailed(key, "conflicts_exhausted");
                _logger.LogWarning(ex, "The Contact Center deadline '{DeadlineKey}' kept losing write races to other transitions; the background sweep will pick it up.", key.SanitizeLogValue());

                return;
            }

            if (_logger.IsEnabled(LogLevel.Debug))
            {
                _logger.LogDebug("The Contact Center deadline '{DeadlineKey}' lost a write race to another transition and will run again shortly.", key.SanitizeLogValue());
            }

            ContactCenterDiagnostics.RecordDeadlineConflictRetry(key);
            TrySchedule(key, _clock.UtcNow, work, replaceExisting: false, minimumDelay: MinimumRescheduleDelay, conflictRetries: entry.ConflictRetries + 1);

            return;
        }
        catch (Exception ex)
        {
            // The sweep is still the backstop for this deadline, so a failure here costs precision, not the work.
            ContactCenterDiagnostics.RecordDeadlineFailed(key, CrestAppsOrchardCoreTelemetry.OutcomeError);
            _logger.LogError(ex, "The Contact Center deadline '{DeadlineKey}' could not be processed; the background sweep will pick it up.", key.SanitizeLogValue());

            return;
        }

        if (next is DateTime nextDueUtc)
        {
            TrySchedule(key, nextDueUtc, work, replaceExisting: false, minimumDelay: MinimumRescheduleDelay, conflictRetries: 0);
        }
    }

    private static async Task RunInShellScopeAsync(
        IShellHost shellHost,
        ShellSettings shellSettings,
        IHttpContextAccessor httpContextAccessor,
        Func<IServiceProvider, Task> work)
    {
        var scope = await shellHost.GetScopeAsync(shellSettings);

        // A background HTTP context for the tenant, as Orchard's own background tasks get: services resolved by the
        // work and its after-commit tasks read it. Without one, triggering a workflow from an event the work published
        // failed with a NullReferenceException in TemplatesShapeBindingResolver, which reads HttpContext.Items when it
        // is built. It stays set until the after-commit tasks, which run when the scope is disposed, have finished.
        httpContextAccessor.HttpContext = scope.ShellContext.CreateHttpContext();

        try
        {
            await scope.UsingAsync(shellScope => work(shellScope.ServiceProvider));
        }
        finally
        {
            httpContextAccessor.HttpContext = null;
        }
    }

    private sealed class Entry
    {
        public Entry(Func<IServiceProvider, CancellationToken, Task<DateTime?>> work, int conflictRetries, DateTime dueUtc)
        {
            Work = work;
            ConflictRetries = conflictRetries;
            DueUtc = dueUtc;
        }

        /// <summary>
        /// Gets when the deadline was due, which its run measures its lateness against.
        /// </summary>
        public DateTime DueUtc { get; }

        public Func<IServiceProvider, CancellationToken, Task<DateTime?>> Work { get; }

        /// <summary>
        /// Gets how many write races in a row this work has lost before this run.
        /// </summary>
        public int ConflictRetries { get; }

        public ITimer Timer { get; set; }
    }

    private sealed record DeadlineState(ContactCenterDeadlineScheduler Owner, string Key, Entry Entry);
}
