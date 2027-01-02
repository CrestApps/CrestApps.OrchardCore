using System.Net;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using CrestApps.OrchardCore.WorkQueues;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Commerce.IntegrationTests;

/// <summary>
/// The buyer of a site changes its plan: the site keeps running and gets the limits of the plan that is paid for.
/// </summary>
public sealed partial class SitesOfAParentStoreTests
{
    [Fact]
    public async Task AnotherPlan_ChangesWhatTheSiteMayHold_AtOnceWhenItIsDearer_AndAfterThePaidPeriodWhenItIsCheaper()
    {
        // Arrange
        await SoldSiteStore.SeedOtherPlansAsync(_store.Host, ParentStoreFixture.Store);
        using var customer = await _store.CreateCustomerAsync();
        var bought = await _store.BuySiteAsync(customer, NewAddress());
        await _store.RunProvisioningAsync();
        var job = await _store.FindJobAsync(bought.ItemId);
        var path = $"account/subscriptions/{job.SubscriptionId}/plan";

        // Act 1: the dearer plan. The page is sent twice.
        Assert.Contains(path, await customer.GetStringAsync("account/subscriptions", Token), StringComparison.Ordinal);
        var plans = await customer.GetStringAsync(path, Token);
        Assert.Contains("Hosted site light", plans, StringComparison.Ordinal);
        var form = TestForm.Read(await customer.GetStringAsync($"{path}/review?plan={SoldSiteStore.PlusPlanId}", Token), "/plan");
        await CheckoutBrowser.PostAsync(customer, form);
        await CheckoutBrowser.PostAsync(customer, form);

        // Assert 1
        var subscription = await FindSubscriptionAsync(job);
        var child = await _store.FindChildAsync(job);
        Assert.Equal(("Hosted site plus", 59m, null), (subscription.Title, subscription.Amount, subscription.PlanChange));
        Assert.Single(subscription.Events, entry => entry.Type == SubscriptionEventType.Changed);
        Assert.Equal((SoldSiteStore.PlusPlanId, 50), (child.Entry.Plan.PlanId, child.Entry.Plan.Limits["Staff"]));
        Assert.Equal("sold-site", child.Entry.Plan.FeatureProfile);

        // Act 2: the cheaper plan, whose page says what the site loses.
        var review = await customer.GetStringAsync($"{path}/review?plan={SoldSiteStore.LightPlanId}", Token);
        Assert.Contains("Now: 50.", review, StringComparison.Ordinal);
        await CheckoutBrowser.PostAsync(customer, TestForm.Read(review, "/plan"));

        // Assert 2: nothing changes before the paid period ends.
        await SoldSiteStore.RunPlanChangesAsync(_store.Host, ParentStoreFixture.Store);
        subscription = await FindSubscriptionAsync(job);
        Assert.Equal((59m, SubscriptionPlanChangeState.Scheduled, subscription.CurrentPeriodEndUtc), (subscription.Amount, subscription.PlanChange.State, subscription.PlanChange.EffectiveUtc));
        Assert.Equal(50, (await _store.FindChildAsync(job)).Entry.Plan.Limits["Staff"]);

        // Act 3
        await EndPaidPeriodAsync(job);
        await SoldSiteStore.RunPlanChangesAsync(_store.Host, ParentStoreFixture.Store);

        // Assert 3
        subscription = await FindSubscriptionAsync(job);
        Assert.Equal(("Hosted site light", 9m, null), (subscription.Title, subscription.Amount, subscription.PlanChange));
        Assert.Equal(1, (await _store.FindChildAsync(job)).Entry.Plan.Limits["Staff"]);
    }

    [Fact]
    public async Task AnotherPersonsSubscription_IsNotFound()
    {
        using var customer = await _store.CreateCustomerAsync();
        using var other = await _store.CreateCustomerAsync();
        var bought = await _store.BuySiteAsync(customer, NewAddress());

        foreach (var page in new[] { "plan", $"plan/review?plan={SoldSiteStore.PlusPlanId}" })
        {
            using var answer = await other.GetAsync($"account/subscriptions/{bought.SubscriptionId}/{page}", Token);
            Assert.Equal(HttpStatusCode.NotFound, answer.StatusCode);
        }

        // The site isn't made yet, so its plan stays for now.
        Assert.Contains("is still being made", await customer.GetStringAsync($"account/subscriptions/{bought.SubscriptionId}/plan", Token), StringComparison.Ordinal);
    }

    [Fact]
    public async Task APlanTheStoreInvoicesItself_PutsTheDifferenceOnTheLedger()
    {
        // Arrange
        await SoldSiteStore.SeedOtherPlansAsync(_store.Host, ParentStoreFixture.Store);
        using var customer = await _store.CreateCustomerAsync();
        var bought = await _store.BuySiteAsync(customer, NewAddress(), payLater: true);
        await _store.InStoreAsync(async services =>
        {
            var owed = Assert.Single(await services.GetRequiredService<ITransactionStore>().GetByCheckoutSessionAsync(bought.CheckoutSessionId, Token));

            return await services.GetRequiredService<ITransactionCommandService>().RecordOfflinePaymentAsync(owed.ItemId, owed.OutstandingAmount, "bank", "Received.", Token);
        });
        await _store.RunProvisioningAsync();
        var path = $"account/subscriptions/{bought.SubscriptionId}/plan";

        // Act
        await CheckoutBrowser.PostAsync(customer, TestForm.Read(await customer.GetStringAsync($"{path}/review?plan={SoldSiteStore.PlusPlanId}", Token), "/plan"));

        // Assert
        var transactions = await _store.InStoreAsync(services => services.GetRequiredService<ITransactionStore>().GetByCheckoutSessionAsync(bought.CheckoutSessionId, Token));
        var subscription = await FindSubscriptionAsync(bought);
        var cycle = Assert.Single(transactions, transaction => transaction.Recurrence is not null);
        var difference = Assert.Single(transactions, transaction => transaction.Recurrence is null);
        Assert.Equal(("Hosted site plus", 59m), (subscription.Title, subscription.Amount));
        Assert.Equal((59m, "Hosted site plus"), (cycle.Recurrence.CycleAmount, cycle.Recurrence.NextTitle));
        Assert.Equal(TransactionStatus.Outstanding, difference.Status);
        Assert.InRange(difference.TotalAmount, 29.5m, 30m);
    }

    private Task<Subscription> FindSubscriptionAsync(TenantProvisioningJob job)
        => _store.InStoreAsync(async services => await services.GetRequiredService<ISubscriptionManager>().FindByIdAsync(job.SubscriptionId, Token));

    // Moves the agreement to the end of its period, and the work that waits for it with it.
    private Task<object> EndPaidPeriodAsync(TenantProvisioningJob job)
        => _store.InStoreAsync<object>(async services =>
        {
            var subscriptions = services.GetRequiredService<ISubscriptionManager>();
            var subscription = await subscriptions.FindByIdAsync(job.SubscriptionId, Token);
            var now = services.GetRequiredService<IClock>().UtcNow;

            subscription.PlanChange.EffectiveUtc = now;
            await subscriptions.UpdateAsync(subscription, cancellationToken: Token);
            await services.GetRequiredService<ILeasedWorkQueue<SubscriptionPlanChangeWork>>().EnqueueAsync(
                new SubscriptionPlanChangeWork { ItemId = Guid.NewGuid().ToString("N")[..26], SubscriptionId = job.SubscriptionId, NextAttemptUtc = now },
                Token);

            return job;
        });
}
