using CrestApps.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.OutboundRules;
using CrestApps.OrchardCore.Omnichannel.Voice.Models;
using CrestApps.OrchardCore.OutboundRules;
using CrestApps.OrchardCore.OutboundRules.Core.Models;
using CrestApps.OrchardCore.OutboundRules.Core.Services;
using CrestApps.OrchardCore.OutboundRules.Services;
using CrestApps.OrchardCore.Telephony;
using CrestApps.OrchardCore.Telephony.Services;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Omnichannel.Voice.Services;

/// <summary>
/// What an AI's call needs from the outside: the media provider that carries it, the permission to connect the person to
/// somebody else, and what the outbound rules ask it to say.
/// </summary>
public sealed class VoiceAgentOutboundCalls
{
    // Met by the words the call begins with.
    private static readonly string[] _saidInTheOpening =
    [
        OutboundObligationKinds.DiscloseArtificialVoice,
        OutboundObligationKinds.IdentifyCaller,
        OutboundObligationKinds.DiscloseRecording,
        OutboundObligationKinds.RecordingConsentOfAll,
    ];

    private readonly IVoiceAgentMediaProviderResolver _mediaResolver;
    private readonly OutboundTransfers _transfers;
    private readonly IOutboundObligationReporter _obligations;
    private readonly ISiteService _siteService;

    /// <summary>
    /// Initializes a new instance of the <see cref="VoiceAgentOutboundCalls"/> class.
    /// </summary>
    /// <param name="mediaResolver">Finds the media provider.</param>
    /// <param name="transfers">Asks the outbound rules for a transfer.</param>
    /// <param name="obligations">Is told which duties were met.</param>
    /// <param name="siteService">Gives the site's name.</param>
    public VoiceAgentOutboundCalls(
        IVoiceAgentMediaProviderResolver mediaResolver,
        OutboundTransfers transfers,
        IOutboundObligationReporter obligations,
        ISiteService siteService)
    {
        _mediaResolver = mediaResolver;
        _transfers = transfers;
        _obligations = obligations;
        _siteService = siteService;
    }

    /// <summary>
    /// Finds the provider with a name, or else the default one.
    /// </summary>
    /// <param name="providerName">The provider's technical name.</param>
    public IVoiceAgentMediaProvider GetMedia(string providerName)
        => _mediaResolver.Get(providerName) ?? _mediaResolver.GetDefault();

    /// <summary>
    /// Asks whether the caller may be connected to a number now.
    /// </summary>
    /// <param name="media">The provider that carries the call.</param>
    /// <param name="activity">The call's activity.</param>
    /// <param name="request">The transfer.</param>
    /// <param name="providerCallId">The caller's call.</param>
    /// <param name="isSideCall">Whether the number is rung on a call of its own first, which shows a caller id.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    public async Task<OutboundTransferPermission> AuthorizeTransferAsync(
        IVoiceAgentMediaProvider media,
        OmnichannelActivity activity,
        AITakeOverRequest request,
        string providerCallId,
        bool isSideCall,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(activity);
        ArgumentNullException.ThrowIfNull(request);

        var callersNumber = isSideCall && request.ShowCallerNumber ? activity.PreferredDestination : null;
        var callerId = callersNumber;

        if (isSideCall && string.IsNullOrWhiteSpace(callerId) && media is IDefaultCallerIdProvider defaults)
        {
            callerId = await defaults.GetDefaultCallerIdAsync(cancellationToken);
        }

        return await _transfers.AuthorizeAsync(
            new OutboundTransferContact
            {
                SourceKey = OmnichannelOutboundSources.AIVoiceTransfer,
                Target = request.TargetPhoneNumber,
                CallerId = callerId,
                OriginalCallerId = callersNumber,
                ConversationId = providerCallId,
                SubjectKind = ActivityOutboundRequests.SubjectKind,
                SubjectId = activity.ItemId,
            },
            cancellationToken);
    }

    /// <summary>
    /// Returns the words the call has to begin with, or <see langword="null"/> when there are none.
    /// </summary>
    /// <param name="activity">The call's activity.</param>
    /// <param name="language">The language of the call.</param>
    /// <param name="recordingDisclosure">The site's own words for a recorded call, when it gives them.</param>
    public async Task<string> GetOpeningNoticeAsync(OmnichannelActivity activity, string language, string recordingDisclosure)
    {
        if (!activity.TryGet<OutboundCallDuties>(out var duties))
        {
            return recordingDisclosure;
        }

        var sentences = new List<string>();

        if (duties.Kinds.Contains(OutboundObligationKinds.DiscloseArtificialVoice) ||
            duties.Kinds.Contains(OutboundObligationKinds.IdentifyCaller))
        {
            sentences.Add(CallOpeningNotice.GetArtificialVoice(language, (await _siteService.GetSiteSettingsAsync())?.SiteName));
        }

        if (!string.IsNullOrWhiteSpace(recordingDisclosure))
        {
            sentences.Add(recordingDisclosure);
        }
        else if (duties.Kinds.Contains(OutboundObligationKinds.DiscloseRecording) ||
            duties.Kinds.Contains(OutboundObligationKinds.RecordingConsentOfAll))
        {
            sentences.Add(CallOpeningNotice.GetRecording(language));
        }

        return sentences.Count == 0 ? null : string.Join(' ', sentences);
    }

    /// <summary>
    /// Records the duties that were met by the call's opening words.
    /// </summary>
    /// <param name="activity">The call's activity.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    public async Task ReportOpeningSaidAsync(OmnichannelActivity activity, CancellationToken cancellationToken = default)
    {
        if (!activity.TryGet<OutboundCallDuties>(out var duties))
        {
            return;
        }

        foreach (var kind in duties.Kinds.Where(kind => _saidInTheOpening.Contains(kind)))
        {
            await _obligations.ReportDoneAsync(duties.AttemptKey, kind, cancellationToken);
        }

        // The person can say at any time that they don't want calls, and is understood.
        if (duties.Kinds.Contains(OutboundObligationKinds.OptOutMechanism))
        {
            await _obligations.ReportDoneAsync(duties.AttemptKey, OutboundObligationKinds.OptOutMechanism, cancellationToken);
        }
    }
}
