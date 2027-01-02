using CrestApps.OrchardCore.Payments.Models;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Models;

namespace CrestApps.OrchardCore.Tests.Subscriptions.PlanChanges;

/// <summary>
/// What a change of plan charges and gives back, and what it leaves on the agreement.
/// </summary>
public sealed class SubscriptionPlanChangesTests
{
    private static readonly DateTime _start = new(2027, 4, 1, 0, 0, 0, DateTimeKind.Utc);

    /// <summary>
    /// April has 30 days. Another interval is charged in full, because its period starts today.
    /// </summary>
    [Theory]
    [InlineData(0, DurationType.Month, 90, 9000, 3000)]
    [InlineData(10 * 24, DurationType.Month, 90, 6000, 2000)]
    [InlineData(10 * 24, DurationType.Month, 15, 1000, 2000)]
    [InlineData((30 * 24) - 1, DurationType.Month, 90, 13, 4)]
    [InlineData(30 * 24, DurationType.Month, 90, 0, 0)]
    [InlineData(31 * 24, DurationType.Month, 90, 0, 0)]
    [InlineData(10 * 24, DurationType.Year, 300, 30000, 2000)]
    [InlineData((30 * 24) - 1, DurationType.Year, 300, 30000, 4)]
    public void Prorate_ChargesTheTimeThatIsLeft_AndGivesBackWhatWasPaidForIt(int hours, DurationType type, decimal amount, int chargedCents, int creditedCents)
        => Assert.Equal(
            (chargedCents / 100m, creditedCents / 100m),
            SubscriptionPlanChanges.Prorate(Agreement(), new SubscriptionPlanOffer { Amount = amount, BillingDuration = 1, DurationType = type }, _start.AddHours(hours)));

    [Fact]
    public void Prorate_RoundsToTheCurrency()
    {
        var subscription = Agreement();

        subscription.Currency = "JPY";
        subscription.Amount = 1000m;

        Assert.Equal((667m, 333m), SubscriptionPlanChanges.Prorate(subscription, new SubscriptionPlanOffer { Amount = 2000m, DurationType = DurationType.Month }, _start.AddDays(20)));
    }

    [Fact]
    public void Complete_PutsTheAgreementOnTheNewPlan_AndKeepsWhatAnotherModuleGranted()
    {
        // Arrange
        var subscription = Agreement();

        subscription.Entitlements.Add(new SubscriptionEntitlement { Kind = "Role", Value = "Starter" });
        subscription.Entitlements.Add(new SubscriptionEntitlement { Kind = "Role", Value = "Member" });
        subscription.Entitlements.Add(new SubscriptionEntitlement { Kind = "Tenant", Value = "riverside" });
        subscription.PlanChange = Change(DurationType.Month);

        // Act
        var changed = SubscriptionPlanChanges.Complete(subscription, _start.AddDays(10));

        // Assert
        Assert.Equal(("plan-pro", "v2", "Pro", 90m), (subscription.ReferenceId, subscription.ReferenceVersionId, subscription.Title, subscription.Amount));
        Assert.Equal(["Member", "Pro", "riverside"], subscription.Entitlements.Select(entitlement => entitlement.Value).Order(StringComparer.Ordinal));
        Assert.Equal("Starter", Assert.Single(changed.RemovedEntitlements).Value);
        Assert.Equal(("plan-starter", "Starter"), (changed.PreviousPlanId, changed.PreviousTitle));
        Assert.Equal((_start, _start.AddMonths(1), 1), (subscription.CurrentPeriodStartUtc, subscription.CurrentPeriodEndUtc, subscription.CyclesBilled));
        Assert.Null(subscription.PlanChange);
        Assert.Equal(_start.AddDays(10), subscription.PlanChangedUtc);
        Assert.Equal((90m, "Pro"), (Assert.Single(subscription.Lines).UnitPrice, Assert.Single(subscription.Lines).Description));
    }

    [Fact]
    public void Complete_StartsAPeriodToday_ForAnotherInterval()
    {
        var subscription = Agreement();

        subscription.PlanChange = Change(DurationType.Year);

        SubscriptionPlanChanges.Complete(subscription, _start.AddDays(10));

        Assert.Equal((_start.AddDays(10), _start.AddDays(10).AddYears(1), 2), (subscription.CurrentPeriodStartUtc, subscription.CurrentPeriodEndUtc, subscription.CyclesBilled));
        Assert.Equal(subscription.CurrentPeriodEndUtc, subscription.NextBillingUtc);
    }

    [Fact]
    public void Complete_KeepsATrialAsItIs()
    {
        var subscription = Agreement();

        subscription.Status = SubscriptionStatus.Trialing;
        subscription.CyclesBilled = 0;
        subscription.TrialEndsUtc = _start.AddMonths(1);
        subscription.PlanChange = Change(DurationType.Year);

        SubscriptionPlanChanges.Complete(subscription, _start.AddDays(10));

        Assert.Equal((_start.AddMonths(1), 0), (subscription.CurrentPeriodEndUtc, subscription.CyclesBilled));
    }

    [Theory]
    [InlineData(SubscriptionPlanChangeState.Scheduled, 0, true)]
    [InlineData(SubscriptionPlanChangeState.Scheduled, -30, true)]
    [InlineData(SubscriptionPlanChangeState.Scheduled, -120, false)]
    [InlineData(SubscriptionPlanChangeState.Requested, 0, false)]
    [InlineData(SubscriptionPlanChangeState.Withdrawing, 0, false)]
    public void AWaitingChange_IsDueAtTheEndOfThePeriod(SubscriptionPlanChangeState state, int minutes, bool isDue)
    {
        var subscription = Agreement();

        subscription.PlanChange = Change(DurationType.Month);
        subscription.PlanChange.State = state;
        subscription.PlanChange.EffectiveUtc = subscription.CurrentPeriodEndUtc;

        Assert.Equal(isDue, SubscriptionPlanChanges.IsDue(subscription, subscription.CurrentPeriodEndUtc.AddMinutes(minutes)));
    }

    private static Subscription Agreement()
        => new()
        {
            ItemId = "subscription-1",
            Title = "Starter",
            Status = SubscriptionStatus.Active,
            ReferenceId = "plan-starter",
            ReferenceVersionId = "v1",
            Currency = "USD",
            Amount = 30m,
            BillingDuration = 1,
            DurationType = DurationType.Month,
            CyclesBilled = 1,
            CurrentPeriodStartUtc = _start,
            CurrentPeriodEndUtc = _start.AddMonths(1),
            NextBillingUtc = _start.AddMonths(1),
        };

    private static SubscriptionPlanChange Change(DurationType type)
        => new()
        {
            Id = "change-1",
            PlanId = "plan-pro",
            PlanVersionId = "v2",
            Title = "Pro",
            Amount = 90m,
            DurationType = type,
            ProrationUtc = _start.AddDays(10),
            EffectiveUtc = _start.AddDays(10),
            Entitlements = [new SubscriptionEntitlement { Kind = "Role", Value = "Member" }, new SubscriptionEntitlement { Kind = "Role", Value = "Pro" }],
            ReplacedKinds = ["Role"],
        };
}
