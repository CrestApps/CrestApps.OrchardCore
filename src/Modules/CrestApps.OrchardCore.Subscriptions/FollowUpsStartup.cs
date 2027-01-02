using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Commerce.Core;
using CrestApps.OrchardCore.Customers.Core;
using CrestApps.OrchardCore.FollowUps;
using CrestApps.OrchardCore.Subscriptions.Core;
using CrestApps.OrchardCore.Subscriptions.Drivers;
using CrestApps.OrchardCore.Subscriptions.FollowUps;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.Timeline;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Subscriptions;

/// <summary>
/// Registers the e-mails a subscriber gets about a failed renewal and the end of a trial, which Follow-ups sends on the
/// schedule of its settings page. Without Follow-ups nothing is sent, and a subscription's life is the same.
/// </summary>
[RequireFeatures(CheckoutConstants.Features.Area, FollowUpsConstants.Features.FollowUps)]
public sealed class FollowUpsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCustomersCore();
        services.TryAddScoped<SubscriptionNoticeSender>();
        services.AddScoped<ISubscriptionLifecycleHandler, SubscriptionFollowUpScheduler>();
        services.AddTimelineAccessProvider<SubscriptionTimelineAccess>();
        services.AddDisplayDriver<SubscriptionAgreement, SubscriptionFollowUpsDisplayDriver>();

        services.AddFollowUpKind<SubscriptionNoticeHandler>(SubscriptionFollowUpKinds.PastDue, kind =>
        {
            kind.DisplayName = LocalizationSource.Create<FollowUpsStartup>("Overdue subscription payment");
            kind.Description = LocalizationSource.Create<FollowUpsStartup>("Tells the subscriber by e-mail that a renewal was not paid and where to pay it. Counted from the failed payment; 0 is as soon as the send window is open.");
            kind.DefaultOffsets = [TimeSpan.Zero, TimeSpan.FromDays(3)];
        });
        services.AddFollowUpKind<SubscriptionNoticeHandler>(SubscriptionFollowUpKinds.GraceEnding, kind =>
        {
            kind.DisplayName = LocalizationSource.Create<FollowUpsStartup>("Last warning before an unpaid subscription ends");
            kind.Description = LocalizationSource.Create<FollowUpsStartup>("Tells the subscriber by e-mail on which day an unpaid subscription stops. Counted back from that day, which follows from the grace days on the 'Subscriptions' settings page.");
            kind.BeforeAnchor = true;
            kind.DefaultOffsets = [TimeSpan.FromDays(1)];
        });
        services.AddFollowUpKind<SubscriptionNoticeHandler>(SubscriptionFollowUpKinds.TrialEnding, kind =>
        {
            kind.DisplayName = LocalizationSource.Create<FollowUpsStartup>("Free trial ending");
            kind.Description = LocalizationSource.Create<FollowUpsStartup>("Tells the subscriber by e-mail when a free trial ends and what it costs after that. Counted back from the end of the trial.");
            kind.BeforeAnchor = true;
            kind.DefaultOffsets = [TimeSpan.FromDays(7), TimeSpan.FromDays(1)];
        });

        services.AddCommerceEmailSender()
            .AddCommerceEmailKind(SubscriptionEmailKinds.PastDue, LocalizationSource.Create<FollowUpsStartup>("Overdue subscription payment"), LocalizationSource.Create<FollowUpsStartup>("{{ Subscription }}: the subscription, such as {{ Subscription.Title }}; {{ SubscriberName }}, {{ Amount }}, {{ PayUrl }}, {{ AccountUrl }} and {{ GraceEnds }}."))
            .AddCommerceEmailKind(SubscriptionEmailKinds.GraceEnding, LocalizationSource.Create<FollowUpsStartup>("Last warning before an unpaid subscription ends"), LocalizationSource.Create<FollowUpsStartup>("{{ Subscription }}: the subscription, such as {{ Subscription.Title }}; {{ SubscriberName }}, {{ Amount }}, {{ PayUrl }}, {{ AccountUrl }} and {{ GraceEnds }}."))
            .AddCommerceEmailKind(SubscriptionEmailKinds.TrialEnding, LocalizationSource.Create<FollowUpsStartup>("Free trial ending"), LocalizationSource.Create<FollowUpsStartup>("{{ Subscription }}: the subscription, such as {{ Subscription.Title }}; {{ SubscriberName }}, {{ Amount }}, {{ PayUrl }}, {{ AccountUrl }} and {{ TrialEnds }}."));
    }
}
