using CrestApps.OrchardCore.Consent;
using Microsoft.Extensions.Localization;
using OrchardCore.Infrastructure;
using OrchardCore.Notifications;

namespace CrestApps.OrchardCore.OutboundRules.Core.Texts;

/// <summary>
/// Says what Orchard Core's notifications by text are for: a message to a user of the site who asked to get them this way.
/// </summary>
public sealed class PurposeNotificationMethodProvider : INotificationMethodProvider
{
    private readonly INotificationMethodProvider _inner;

    /// <summary>
    /// Initializes a new instance of the <see cref="PurposeNotificationMethodProvider"/> class.
    /// </summary>
    /// <param name="inner">The provider that texts.</param>
    public PurposeNotificationMethodProvider(INotificationMethodProvider inner)
    {
        ArgumentNullException.ThrowIfNull(inner);

        _inner = inner;
    }

    /// <inheritdoc/>
    public string Method => _inner.Method;

    /// <inheritdoc/>
    public LocalizedString Name => _inner.Name;

    /// <inheritdoc/>
    public async Task<Result> SendAsync(object notify, INotificationMessage message, CancellationToken cancellationToken = default)
    {
        using (OutboundPurposeScope.Begin(ConsentPurposes.Transactional, OrchardTextSources.Notification))
        {
            return await _inner.SendAsync(notify, message, cancellationToken);
        }
    }
}
