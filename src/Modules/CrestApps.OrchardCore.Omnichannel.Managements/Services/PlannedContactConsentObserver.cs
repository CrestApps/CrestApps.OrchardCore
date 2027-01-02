using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Indexes;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using OrchardCore.Modules;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Omnichannel.Managements.Services;

/// <summary>
/// Cancels the automated calls and messages that are still planned for a person who opted out. Work in a contact center
/// queue leaves it when its activity is cancelled. What an agent does by hand stays: the agent is warned, and dialing is
/// refused.
/// </summary>
internal sealed class PlannedContactConsentObserver : IConsentChangeObserver
{
    /// <summary>
    /// The reason recorded on a cancelled activity.
    /// </summary>
    public const string ReasonCode = "OptedOut";

    private static readonly ActivityStatus[] _planned =
    [
        ActivityStatus.NotStated,
        ActivityStatus.AwaitingAgentResponse,
        ActivityStatus.AwaitingCustomerAnswer,
        ActivityStatus.Pending,
        ActivityStatus.Scheduled,
    ];

    private readonly ISession _session;
    private readonly IOmnichannelActivityManager _activities;
    private readonly IClock _clock;

    public PlannedContactConsentObserver(
        ISession session,
        IOmnichannelActivityManager activities,
        IClock clock)
    {
        _session = session;
        _activities = activities;
        _clock = clock;
    }

    public async Task ConsentChangedAsync(ConsentChangeNotice notice, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(notice);

        // A stop for one purpose leaves the person's other conversations; automated contact is planned for marketing.
        if (!notice.OptedOut || !(string.IsNullOrEmpty(notice.Purpose) || notice.Purpose == ConsentPurposes.Marketing))
        {
            return;
        }

        var activities = new List<OmnichannelActivity>();
        var isContact = !string.IsNullOrEmpty(notice.ContactId) && notice.ContactKind is null or ConsentContactKinds.Contact;

        if (!string.IsNullOrEmpty(notice.Address))
        {
            activities.AddRange(await _session
                .Query<OmnichannelActivity, OmnichannelActivityIndex>(
                    index => index.PreferredDestination == notice.Address && index.Channel == notice.Channel && index.Status.IsIn(_planned),
                    collection: OmnichannelConstants.CollectionName)
                .ListAsync(cancellationToken));
        }

        if (isContact && !string.IsNullOrEmpty(notice.ContactId))
        {
            activities.AddRange(await _session
                .Query<OmnichannelActivity, OmnichannelActivityIndex>(
                    index => index.ContactContentItemId == notice.ContactId && index.Channel == notice.Channel && index.Status.IsIn(_planned),
                    collection: OmnichannelConstants.CollectionName)
                .ListAsync(cancellationToken));
        }

        foreach (var activity in activities.DistinctBy(activity => activity.ItemId))
        {
            // One the person asked for after the stop is theirs, and so is a callback they wait for.
            if (activity.CreatedUtc > notice.HonoredUtc || !IsAutomated(activity))
            {
                continue;
            }

            activity.Status = ActivityStatus.Cancelled;
            activity.TerminalReasonCode = ReasonCode;
            activity.CompletedUtc ??= _clock.UtcNow;
            await _activities.UpdateAsync(activity, cancellationToken: cancellationToken);
        }
    }

    private static bool IsAutomated(OmnichannelActivity activity)
        => activity.Source is not (ActivitySources.Callback or ActivitySources.Inbound)
            && (activity.InteractionType == ActivityInteractionType.Automated || ActivitySources.IsDialer(activity.Source));
}
