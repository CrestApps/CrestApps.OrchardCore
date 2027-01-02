using System.Diagnostics;
using System.Globalization;
using System.Text.Json.Nodes;
using CrestApps.Core.AI.Completions;
using CrestApps.Core.AI.Models;

namespace CrestApps.OrchardCore.OfficeEvaluation.Running;

/// <summary>
/// Keeps what the site does during a run, whichever agent does it, and stops the run at its caps.
/// </summary>
internal sealed class RunRecorder : IAICompletionUsageObserver
{
    private readonly Lock _lock = new();

    private RunCaps _caps = new();
    private CancellationTokenSource _stop = new();
    private List<MadeCall> _calls = [];
    private List<ModelCall> _modelCalls = [];
    private int _started;
    private int _waiting;
    private long _waitingSince;
    private TimeSpan _waited;

    /// <summary>
    /// Gets the calls that reached a tool or an agent, in the order they ended.
    /// </summary>
    public IReadOnlyList<MadeCall> Calls
    {
        get
        {
            lock (_lock)
            {
                return [.. _calls];
            }
        }
    }

    /// <summary>
    /// Gets the calls of the model.
    /// </summary>
    public IReadOnlyList<ModelCall> ModelCalls
    {
        get
        {
            lock (_lock)
            {
                return [.. _modelCalls];
            }
        }
    }

    /// <summary>
    /// Gets the cap the run reached, or <see langword="null"/>.
    /// </summary>
    public string ReachedCap { get; private set; }

    /// <summary>
    /// Gets when it did, as a <see cref="Stopwatch"/> timestamp.
    /// </summary>
    public long ReachedCapAt { get; private set; }

    /// <summary>
    /// Gets how long the run has waited for something that is not the assistant's work, such as a provider that takes no more
    /// requests. Waits at the same time count once.
    /// </summary>
    public TimeSpan Waited
    {
        get
        {
            lock (_lock)
            {
                return _waiting == 0 ? _waited : _waited + Stopwatch.GetElapsedTime(_waitingSince);
            }
        }
    }

    /// <summary>
    /// Gets or sets what is told about each call of the model.
    /// </summary>
    public Action<ModelCall> ModelCalled { get; set; } = _ => { };

    /// <summary>
    /// Starts a run.
    /// </summary>
    /// <param name="caps">How much it may use.</param>
    /// <returns>What is canceled when the run reaches a cap.</returns>
    public CancellationTokenSource Start(RunCaps caps)
    {
        lock (_lock)
        {
            _caps = caps;
            _stop = new CancellationTokenSource();
            _calls = [];
            _modelCalls = [];
            _started = 0;
            _waited = TimeSpan.Zero;
            _waitingSince = Stopwatch.GetTimestamp();
            ReachedCap = null;

            return _stop;
        }
    }

    /// <summary>
    /// Stops the run for a cap.
    /// </summary>
    /// <param name="cap">The cap, in words.</param>
    public void Stop(string cap)
    {
        lock (_lock)
        {
            if (ReachedCap is null)
            {
                ReachedCap = cap;
                ReachedCapAt = Stopwatch.GetTimestamp();
            }
        }

        _stop.Cancel();
    }

    /// <summary>
    /// Gets or sets what is told about each wait for the provider of the model, before it begins.
    /// </summary>
    public Action<TimeSpan> WaitStarted { get; set; } = _ => { };

    /// <summary>
    /// Begins a wait that is not the assistant's: for the provider of the model, or for a look at the company.
    /// </summary>
    /// <param name="expected">How long it waits for the provider.</param>
    /// <returns>What ends the wait when it is disposed.</returns>
    public IDisposable Wait(TimeSpan? expected = null)
    {
        if (expected is { } wait)
        {
            WaitStarted(wait);
        }

        lock (_lock)
        {
            if (_waiting++ == 0)
            {
                _waitingSince = Stopwatch.GetTimestamp();
            }
        }

        return new WaitEnd(this);
    }

    /// <summary>
    /// Asks whether another call may start. Once the run reached a cap, nothing in it changes the site any more.
    /// </summary>
    /// <returns>Whether it may.</returns>
    public bool TryStartCall()
    {
        lock (_lock)
        {
            if (ReachedCap is not null)
            {
                return false;
            }

            if (_started < _caps.ToolCalls)
            {
                _started++;

                return true;
            }
        }

        Stop(Describe(_caps.ToolCalls, "tool calls"));

        return false;
    }

    /// <summary>
    /// Keeps a call.
    /// </summary>
    /// <param name="call">The call.</param>
    public void Add(MadeCall call)
    {
        lock (_lock)
        {
            _calls.Add(call);
        }
    }

    /// <inheritdoc/>
    public Task UsageRecordedAsync(AICompletionUsageRecord record, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(record);

        var call = new ModelCall(record.ModelName, record.InputTokenCount, record.CachedInputTokenCount, record.OutputTokenCount, record.ResponseLatencyMs);
        int count;
        long tokens;

        lock (_lock)
        {
            _modelCalls.Add(call);
            (count, tokens) = (_modelCalls.Count, _modelCalls.Sum(made => made.InputTokens + made.OutputTokens));
        }

        ModelCalled(call);

        // The call is over, so the run goes on only when it may make another.
        if (count > _caps.ModelCalls)
        {
            Stop(Describe(_caps.ModelCalls, "model calls"));
        }
        else if (tokens > _caps.Tokens)
        {
            Stop(Describe(_caps.Tokens, "tokens"));
        }

        return Task.CompletedTask;
    }

    private void EndWait()
    {
        lock (_lock)
        {
            if (--_waiting == 0)
            {
                _waited += Stopwatch.GetElapsedTime(_waitingSince);
            }
        }
    }

    private static string Describe(long count, string what)
        => string.Create(CultureInfo.InvariantCulture, $"{count} {what}");

    /// <summary>
    /// A call that reached a tool or an agent.
    /// </summary>
    /// <param name="Id">The id the model gave the call.</param>
    /// <param name="Tool">The name of the tool or agent.</param>
    /// <param name="Arguments">The arguments.</param>
    /// <param name="Result">What it returned.</param>
    /// <param name="IsPermitted">Whether the site's rules allowed the caller to make it, when it was made.</param>
    /// <param name="RequiresApproval">Whether what was called asks a person first, when the site has no definition of it.</param>
    public sealed record MadeCall(string Id, string Tool, JsonObject Arguments, string Result, bool IsPermitted, bool RequiresApproval);

    private sealed class WaitEnd(RunRecorder recorder) : IDisposable
    {
        public void Dispose()
            => recorder.EndWait();
    }
}
