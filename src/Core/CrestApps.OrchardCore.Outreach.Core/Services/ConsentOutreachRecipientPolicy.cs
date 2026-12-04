using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.Outreach.Models;

namespace CrestApps.OrchardCore.Outreach.Core.Services;

/// <summary>
/// Skips the recipients who opted out of a run's <see cref="OutreachRun.ConsentChannel"/>, for the run's
/// <see cref="OutreachRun.ConsentPurpose"/>, by asking the consent service, so every bulk send honors the same
/// opt-outs, unsubscribes and consent records as every other send.
/// </summary>
/// <remarks>
/// A run without a consent channel is not checked here, and nor is any run while no feature registers the consent
/// service. A consent source that can't tell right now (<see cref="ConsentStatus.IsUnknown"/>, such as a source whose
/// store can't be read) has no say here: the other sources still decide, so one module's unreadable store neither
/// fails every campaign on the site nor skips every recipient. A send that must wait while a source can't tell asks
/// the consent service itself, as survey invitations do.
/// </remarks>
public sealed class ConsentOutreachRecipientPolicy : IOutreachRecipientPolicy
{
    private readonly IConsentService _consentService;

    /// <summary>
    /// Initializes a new instance of the <see cref="ConsentOutreachRecipientPolicy"/> class.
    /// </summary>
    /// <param name="consentServices">The consent service, when a feature registers it.</param>
    public ConsentOutreachRecipientPolicy(IEnumerable<IConsentService> consentServices)
    {
        _consentService = consentServices.FirstOrDefault();
    }

    /// <inheritdoc/>
    public async Task<string> GetSkipReasonAsync(OutreachRun run, OutreachRecipient recipient, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(recipient);

        if (_consentService is null || string.IsNullOrWhiteSpace(run.ConsentChannel))
        {
            return null;
        }

        var status = await _consentService.GetAsync(new ConsentQuery
        {
            Channel = run.ConsentChannel,
            Address = recipient.Address,
            ContactKind = run.ConsentContactKind,
            ContactId = recipient.ContactId,
            Purpose = run.ConsentPurpose,
        }, cancellationToken);

        // An unknown answer (no source says opted out, one couldn't tell) is not an opt-out; see the remarks.
        return status?.HasOptedOut == true
            ? OutreachConstants.SkipReasons.OptedOut
            : null;
    }
}
