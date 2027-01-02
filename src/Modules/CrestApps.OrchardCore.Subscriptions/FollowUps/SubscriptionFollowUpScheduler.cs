using CrestApps.OrchardCore.Customers.Models;
using CrestApps.OrchardCore.FollowUps.Models;
using CrestApps.OrchardCore.FollowUps.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Subscriptions.Core;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Subscriptions.FollowUps;

/// <summary>
/// Starts the notices of a subscription when a renewal fails or a trial starts, and ends them when it is paid, canceled or
/// over, in the same save as the change itself.
/// </summary>
internal sealed class SubscriptionFollowUpScheduler : SubscriptionLifecycleHandlerBase
{
    private readonly IFollowUpService _followUps;
    internal readonly IStringLocalizer S;

    public SubscriptionFollowUpScheduler(
        IFollowUpService followUps,
        IStringLocalizer<SubscriptionFollowUpScheduler> stringLocalizer)
    {
        _followUps = followUps;
        S = stringLocalizer;
    }

    public override async Task ChangedAsync(SubscriptionLifecycleContext context)
    {
        if (context?.Subscription is not { } subscription)
        {
            return;
        }

        var followUps = await _followUps.ListBySubjectAsync(SubjectOf(subscription));
        var isPastDue = subscription.Status == SubscriptionStatus.PastDue;
        var isTrialing = subscription.Status == SubscriptionStatus.Trialing && !subscription.CancelAtPeriodEnd;

        await ApplyAsync(context, followUps, SubscriptionFollowUpKinds.PastDue, isPastDue, subscription.PastDueSinceUtc);
        await ApplyAsync(context, followUps, SubscriptionFollowUpKinds.GraceEnding, isPastDue, subscription.GraceEndsUtc);
        await ApplyAsync(context, followUps, SubscriptionFollowUpKinds.TrialEnding, isTrialing, subscription.TrialEndsUtc);
    }

    private async Task ApplyAsync(SubscriptionLifecycleContext context, IReadOnlyList<FollowUp> followUps, string kind, bool applies, DateTime? anchorUtc)
    {
        var ofKind = followUps.Where(followUp => string.Equals(followUp.Kind, kind, StringComparison.OrdinalIgnoreCase)).ToArray();

        if (!applies)
        {
            if (ofKind.Any(followUp => followUp.IsOpen))
            {
                await _followUps.CancelAsync(kind, SubjectOf(context.Subscription), ReasonOf(context.Subscription));
            }

            return;
        }

        // One per failure and per trial. Another change meanwhile, such as the provider reporting the same failure again, never
        // starts over, and neither does one that somebody stopped by hand.
        if (anchorUtc is not { } anchor || !context.StatusChanged && ofKind.Any(followUp => followUp.AnchorUtc == anchor))
        {
            return;
        }

        await _followUps.ScheduleAsync(new FollowUpRequest
        {
            Kind = kind,
            Subject = SubjectOf(context.Subscription),
            AnchorUtc = anchor,
            Recipient = new PartyRef(context.Subscription.OwnerKind == CustomerOwnerKind.Guest ? PartyKinds.Guest : PartyKinds.User, context.Subscription.OwnerId),
        });
    }

    private string ReasonOf(Subscription subscription)
        => subscription.Status switch
        {
            SubscriptionStatus.Active => S["The subscription is active."],
            SubscriptionStatus.Trialing => S["The subscription is in its trial."],
            SubscriptionStatus.PastDue => S["The trial is over."],
            SubscriptionStatus.Paused => S["Billing is paused."],
            SubscriptionStatus.Canceled => S["The subscription was canceled."],
            _ => S["The subscription has ended."],
        };

    private static RecordRef SubjectOf(Subscription subscription)
        => new(SubscriptionConstants.RecordKind, subscription.ItemId);
}
