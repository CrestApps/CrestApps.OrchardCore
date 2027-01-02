using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.Consent.StopRequests;
using CrestApps.OrchardCore.Omnichannel.Core.Models;

namespace CrestApps.OrchardCore.Omnichannel.Core.Services;

/// <summary>
/// Listens to what a person writes or says to an automated conversation: a clear request to stop is recorded at once,
/// an unclear one is kept for somebody to read.
/// </summary>
public sealed class StopRequestIntake
{
    /// <summary>
    /// The source a stop heard in a conversation is recorded with.
    /// </summary>
    public const string Source = "Conversation";

    private readonly IConsentService _consent;
    private readonly IEnumerable<IStopRequestService> _requests;

    /// <summary>
    /// Initializes a new instance of the <see cref="StopRequestIntake"/> class.
    /// </summary>
    /// <param name="consent">Records a stop.</param>
    /// <param name="requests">Keeps an unclear one; empty when the site has no consent records.</param>
    public StopRequestIntake(
        IConsentService consent,
        IEnumerable<IStopRequestService> requests)
    {
        _consent = consent;
        _requests = requests;
    }

    /// <summary>
    /// Says what a message is.
    /// </summary>
    /// <param name="channel">The channel it came on, one of <see cref="ConsentChannels"/>.</param>
    /// <param name="text">What the person wrote or said.</param>
    /// <returns>What it is.</returns>
    public static StopRequestKind Classify(string channel, string text)
        => StopRequestClassifier.Classify(
            text,
            OmnichannelSmsComplianceHelper.DefaultOptOutKeywords,
            string.Equals(channel, ConsentChannels.Phone, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Handles what a person wrote or said.
    /// </summary>
    /// <param name="heard">What they wrote or said, and who they are.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>What it was.</returns>
    public async Task<StopRequestKind> HearAsync(StopRequest heard, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(heard);

        if (string.IsNullOrWhiteSpace(heard.Address))
        {
            return StopRequestKind.None;
        }

        var kind = Classify(heard.Channel, heard.Text);

        if (kind == StopRequestKind.Stop)
        {
            await RecordAsync(heard, cancellationToken);
        }
        else if (kind == StopRequestKind.Unclear)
        {
            foreach (var requests in _requests)
            {
                await requests.AddAsync(heard, cancellationToken);
            }
        }

        return kind;
    }

    // More than one part of the site can hear the same message: the first one records it.
    private async Task RecordAsync(StopRequest heard, CancellationToken cancellationToken)
    {
        if ((await _consent.GetAsync(heard.Channel, heard.Address, heard.ContactId, cancellationToken)).HasOptedOut)
        {
            return;
        }

        await _consent.RecordAsync(heard.Channel, heard.Address, new ConsentChange
        {
            OptedOut = true,
            Source = Source,
            ContactKind = heard.ContactKind,
            ContactId = heard.ContactId,
            ReceivedUtc = heard.ReceivedUtc == default ? null : heard.ReceivedUtc,
            ReceivedOn = heard.Channel,
        }, cancellationToken);
    }
}
