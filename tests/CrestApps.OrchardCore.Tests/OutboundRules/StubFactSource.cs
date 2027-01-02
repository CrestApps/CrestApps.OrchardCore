using CrestApps.OrchardCore.OutboundRules.Facts;

namespace CrestApps.OrchardCore.Tests.OutboundRules;

/// <summary>
/// Gives the gate facts a test sets.
/// </summary>
/// <param name="facts">The facts.</param>
internal sealed class StubFactSource(params OutboundFact[] facts) : IOutboundFactSource
{
    public IReadOnlyCollection<string> Keys { get; } = [.. facts.Select(fact => fact.Key)];

    public Task<IReadOnlyCollection<OutboundFact>> CollectAsync(OutboundFactContext context, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyCollection<OutboundFact>>(facts);
}
