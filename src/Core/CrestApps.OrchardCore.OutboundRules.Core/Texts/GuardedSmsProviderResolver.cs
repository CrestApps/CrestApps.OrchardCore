using CrestApps.OrchardCore.OutboundRules.Services;
using Microsoft.Extensions.Logging;
using OrchardCore.Sms;

namespace CrestApps.OrchardCore.OutboundRules.Core.Texts;

/// <summary>
/// Puts the outbound rules in front of every SMS provider of the site. Orchard Core's SMS service, its settings page and
/// every feature that picks a provider by name get their provider here.
/// </summary>
public sealed class GuardedSmsProviderResolver : ISmsProviderResolver
{
    private readonly ISmsProviderResolver _inner;
    private readonly IOutboundLegGuard _guard;
    private readonly OutboundTexts _texts;
    private readonly ILogger<GuardedSmsProvider> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="GuardedSmsProviderResolver"/> class.
    /// </summary>
    /// <param name="inner">The resolver that was registered.</param>
    /// <param name="guard">Uses the permits.</param>
    /// <param name="texts">Asks for texts without a permit.</param>
    /// <param name="logger">The logger of the providers.</param>
    public GuardedSmsProviderResolver(
        ISmsProviderResolver inner,
        IOutboundLegGuard guard,
        OutboundTexts texts,
        ILogger<GuardedSmsProvider> logger)
    {
        ArgumentNullException.ThrowIfNull(inner);

        _inner = inner;
        _guard = guard;
        _texts = texts;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task<ISmsProvider> GetAsync(string name = null)
    {
        var provider = await _inner.GetAsync(name);

        return provider is null or IGuardedSmsProvider
            ? provider
            : new GuardedSmsProvider(provider, _guard, _texts, _logger);
    }
}
