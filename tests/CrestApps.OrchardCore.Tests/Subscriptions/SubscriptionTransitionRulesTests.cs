using CrestApps.OrchardCore.Payments.Models;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Tests.Subscriptions.Fakes;

namespace CrestApps.OrchardCore.Tests.Subscriptions;

/// <summary>
/// The agreement's page offers Resume exactly when the lifecycle service takes it: the page had a rule of its own, which
/// offered it for a fixed term that had billed every cycle, and the service then refused.
/// </summary>
public sealed class SubscriptionTransitionRulesTests
{
    private static readonly DateTime _now = new(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(SubscriptionStatus.Paused, true)]
    [InlineData(SubscriptionStatus.PastDue, true)]
    [InlineData(SubscriptionStatus.Expired, true)]
    [InlineData(SubscriptionStatus.Active, false)]
    [InlineData(SubscriptionStatus.Trialing, false)]
    [InlineData(SubscriptionStatus.Canceled, false)]
    [InlineData(SubscriptionStatus.Incomplete, false)]
    public void CanResume_FollowsTheStatus(SubscriptionStatus status, bool expected)
    {
        // Act & Assert
        Assert.Equal(expected, CanResume(Create(status)));
    }

    [Theory]
    [InlineData(3, -45, false)]
    [InlineData(3, -10, true)]
    [InlineData(4, -45, true)]
    [InlineData(null, -45, true)]
    public void CanResume_AnExpiredFixedTerm_OnlyWhileSomethingIsLeftOfIt(int? cycleLimit, int periodStartedDays, bool expected)
    {
        // Arrange
        var subscription = Create(SubscriptionStatus.Expired);
        subscription.BillingCycleLimit = cycleLimit;
        subscription.CurrentPeriodStartUtc = _now.AddDays(periodStartedDays);
        subscription.CurrentPeriodEndUtc = _now.AddDays(-1);

        // Act & Assert
        Assert.Equal(expected, CanResume(subscription));
    }

    [Theory]
    [InlineData("Stripe", false, false, false)]
    [InlineData("PayLater", true, false, false)]
    [InlineData("PayLater", false, true, false)]
    [InlineData("PayLater", false, false, true)]
    public void CanResume_AnExpiredAgreement_OnlyWhenThisSiteBillsItAndNobodyCanceledIt(string provider, bool canceled, bool cancelsAtPeriodEnd, bool expected)
    {
        // Arrange
        var subscription = Create(SubscriptionStatus.Expired);
        subscription.ProviderKey = provider;
        subscription.CanceledUtc = canceled ? _now.AddDays(-30) : null;
        subscription.CancelAtPeriodEnd = cancelsAtPeriodEnd;

        // Act & Assert
        Assert.Equal(expected, CanResume(subscription));
    }

    private static bool CanResume(Subscription subscription)
        => SubscriptionTransitionRules.CanResume(subscription, new FakePaymentProviderResolver("PayLater"), _now);

    private static Subscription Create(SubscriptionStatus status)
        => new()
        {
            ItemId = "sub-1",
            Status = status,
            ProviderKey = "PayLater",
            ProviderSubscriptionId = "ref-1",
            BillingDuration = 1,
            DurationType = DurationType.Month,
            CyclesBilled = 3,
            CurrentPeriodStartUtc = _now.AddDays(-40),
            CurrentPeriodEndUtc = _now.AddDays(-9),
        };
}
