using CrestApps.OrchardCore.Numbering;

namespace CrestApps.OrchardCore.Tests.EftOrigination;

/// <summary>
/// A number sequence another request can hold, as the real one reports it: with a timeout.
/// </summary>
internal sealed class BusyNumberSequence : INumberSequence
{
    private readonly INumberSequence _inner;

    public BusyNumberSequence(INumberSequence inner)
    {
        _inner = inner;
    }

    public bool IsBusy { get; set; }

    public Task<long> NextAsync(string series, NumberSequenceOptions options = null, CancellationToken cancellationToken = default)
        => IsBusy ? throw new TimeoutException() : _inner.NextAsync(series, options, cancellationToken);

    public Task<long?> GetLastAsync(string series, CancellationToken cancellationToken = default)
        => _inner.GetLastAsync(series, cancellationToken);

    public Task SetNextAsync(string series, long next, CancellationToken cancellationToken = default)
        => IsBusy ? throw new TimeoutException() : _inner.SetNextAsync(series, next, cancellationToken);
}
