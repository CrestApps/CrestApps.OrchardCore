using CrestApps.OrchardCore.OutboundRules.Core.Models;
using CrestApps.OrchardCore.OutboundRules.Core.Services;
using CrestApps.OrchardCore.Telephony;

namespace CrestApps.OrchardCore.ContactCenter.Core.OutboundRules;

/// <summary>
/// Finds the provider that carries a call and gives the leg to send the call on to.
/// </summary>
public sealed class ContactCenterTransferLegs
{
    private readonly IContactCenterVoiceProviderResolver _voiceProviderResolver;
    private readonly OutboundTransfers _transfers;

    /// <summary>
    /// Initializes a new instance of the <see cref="ContactCenterTransferLegs"/> class.
    /// </summary>
    /// <param name="voiceProviderResolver">Finds the provider that carries a call.</param>
    /// <param name="transfers">Asks the outbound rules.</param>
    public ContactCenterTransferLegs(
        IContactCenterVoiceProviderResolver voiceProviderResolver,
        OutboundTransfers transfers)
    {
        _voiceProviderResolver = voiceProviderResolver;
        _transfers = transfers;
    }

    /// <summary>
    /// Finds the provider that carries a call.
    /// </summary>
    /// <param name="providerName">The provider's technical name.</param>
    public IContactCenterVoiceProvider GetProvider(string providerName)
        => _voiceProviderResolver.Get(providerName);

    /// <summary>
    /// Asks whether the call may go to the target now.
    /// </summary>
    /// <param name="provider">The provider that carries the call.</param>
    /// <param name="contact">The transfer. Without a caller id, the provider's own is judged.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    public async Task<OutboundTransferPermission> AuthorizeAsync(
        IContactCenterVoiceProvider provider,
        OutboundTransferContact contact,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(contact);

        if (string.IsNullOrWhiteSpace(contact.CallerId) && provider is IDefaultCallerIdProvider defaults)
        {
            contact = contact with
            {
                CallerId = await defaults.GetDefaultCallerIdAsync(cancellationToken),
            };
        }

        return await _transfers.AuthorizeAsync(contact, cancellationToken);
    }
}
