using CrestApps.OrchardCore.Marketing.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Models;
using OrchardCore.Documents;

namespace CrestApps.OrchardCore.Marketing.Services;

/// <summary>
/// Reads how far a campaign has got: its outreach run's counts, put together with what the messaging outbox later did
/// with the e-mails the sending address held back (its limits, a mail server that was briefly unreachable). A held
/// e-mail shows as waiting, not as sent, and one the outbox gave up on as failed.
/// </summary>
public sealed class CampaignProgressReader
{
    private readonly IDocumentManager<MessagingBroadcastQueueOutcomes> _queueOutcomes;

    /// <summary>
    /// Initializes a new instance of the <see cref="CampaignProgressReader"/> class.
    /// </summary>
    /// <param name="queueOutcomes">The document the messaging outbox keeps what it did with held messages in.</param>
    public CampaignProgressReader(IDocumentManager<MessagingBroadcastQueueOutcomes> queueOutcomes)
    {
        _queueOutcomes = queueOutcomes;
    }

    /// <summary>
    /// Returns a campaign's progress. The outbox's document is cached, so a list of campaigns reads it once.
    /// </summary>
    /// <param name="campaign">The campaign.</param>
    public async Task<CampaignProgress> GetAsync(Campaign campaign)
    {
        ArgumentNullException.ThrowIfNull(campaign);

        // The outbox counts a campaign's held e-mails under its outreach run.
        var outcome = (await _queueOutcomes.GetOrCreateImmutableAsync()).Find(campaign.OutreachRunId);

        return CampaignProgress.From(campaign, outcome);
    }
}

/// <summary>
/// How far a campaign has got, as it is shown.
/// </summary>
/// <param name="Sent">How many e-mails went out.</param>
/// <param name="Queued">How many e-mails still wait for the sending address to have room.</param>
/// <param name="Skipped">How many recipients it didn't go to: no e-mail address, or they don't accept marketing.</param>
/// <param name="Failed">How many e-mails could not be sent, at once or after waiting.</param>
public readonly record struct CampaignProgress(int Sent, int Queued, int Skipped, int Failed)
{
    /// <summary>
    /// Puts a campaign's counts together with what the messaging outbox did with its held e-mails.
    /// </summary>
    /// <param name="campaign">The campaign.</param>
    /// <param name="outcome">What the outbox did with the held e-mails, or <see langword="null"/> when nothing yet.</param>
    public static CampaignProgress From(Campaign campaign, MessagingBroadcastQueueOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(campaign);

        var progress = MessagingBulkSendProgress.From(campaign.Sent, campaign.Queued, campaign.Failed, outcome);

        // A held e-mail the outbox dropped (the campaign was canceled, or the person opted out or left the list while it
        // waited) is skipped, as the run skips such a recipient.
        return new(progress.Sent, progress.Queued, campaign.Skipped + progress.SkippedLater, progress.Failed);
    }
}
