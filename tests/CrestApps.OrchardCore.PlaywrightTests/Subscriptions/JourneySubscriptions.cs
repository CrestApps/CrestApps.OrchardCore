using CrestApps.OrchardCore.Payments.Models;
using CrestApps.OrchardCore.Subscriptions.Core;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.Testing;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.PlaywrightTests.Subscriptions;

/// <summary>
/// The subscription agreements the journeys act on.
/// </summary>
internal static class JourneySubscriptions
{
    /// <summary>
    /// Enables Subscriptions.
    /// </summary>
    /// <param name="host">The host.</param>
    public static Task SetUpAsync(OrchardTestHost host)
        => host.EnableFeaturesAsync(ShellSettings.DefaultShellName, SubscriptionConstants.Features.Area);

    /// <summary>
    /// Creates an agreement this site bills itself, monthly.
    /// </summary>
    /// <param name="host">The host.</param>
    /// <param name="title">The agreement's title.</param>
    /// <param name="status">Its status.</param>
    /// <param name="change">What else is particular to it, given the current time.</param>
    /// <returns>The agreement's ID.</returns>
    public static Task<string> CreateAsync(OrchardTestHost host, string title, SubscriptionStatus status, Action<Subscription, DateTime> change = null)
        => host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var subscriptions = services.GetRequiredService<ISubscriptionManager>();
            var now = services.GetRequiredService<IClock>().UtcNow;
            var subscription = await subscriptions.NewAsync();

            subscription.Title = title;
            subscription.Status = status;
            subscription.GuestContactName = "Sam Lee";
            subscription.GuestContactEmail = "sam@example.com";
            subscription.BilledOffline = true;
            subscription.Currency = "USD";
            subscription.Amount = 25m;
            subscription.BillingDuration = 1;
            subscription.DurationType = DurationType.Month;
            subscription.CyclesBilled = 3;
            subscription.CurrentPeriodStartUtc = now.AddDays(-10);
            subscription.CurrentPeriodEndUtc = now.AddDays(20);
            subscription.CreatedUtc = now.AddDays(-70);
            subscription.UpdatedUtc = now.AddDays(-1);
            subscription.Events.Add(new SubscriptionEvent { CreatedUtc = now.AddDays(-70), Type = SubscriptionEventType.Created, Message = "Created from a checkout." });

            change?.Invoke(subscription, now);

            await subscriptions.CreateAsync(subscription);

            return subscription.ItemId;
        });

    /// <summary>
    /// A fixed term that billed every cycle it was sold for and whose last period is over.
    /// </summary>
    /// <param name="subscription">The agreement.</param>
    /// <param name="now">The current time.</param>
    public static void FinishedTerm(Subscription subscription, DateTime now)
    {
        subscription.BillingCycleLimit = 3;
        subscription.CyclesBilled = 3;
        subscription.CurrentPeriodStartUtc = now.AddDays(-45);
        subscription.CurrentPeriodEndUtc = now.AddDays(-14);
        subscription.Events.Add(new SubscriptionEvent { CreatedUtc = now.AddDays(-14), Type = SubscriptionEventType.Expired, Message = "The subscription reached the number of billing cycles it was sold for." });
    }

    /// <summary>
    /// A trial with ten days left, in which nothing was billed.
    /// </summary>
    /// <param name="subscription">The agreement.</param>
    /// <param name="now">The current time.</param>
    public static void RunningTrial(Subscription subscription, DateTime now)
    {
        subscription.CyclesBilled = 0;
        subscription.CurrentPeriodStartUtc = now.AddDays(-4);
        subscription.CurrentPeriodEndUtc = now.AddDays(10);
        subscription.TrialEndsUtc = now.AddDays(10);
        subscription.Events.Add(new SubscriptionEvent { CreatedUtc = now.AddDays(-1), Type = SubscriptionEventType.Paused, Message = "Paused at the customer's request." });
    }
}
