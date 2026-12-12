using CrestApps.Core.Services;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Core.Indexes;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Numbering;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Agreements;

/// <summary>
/// The agreement life cycle (WP06-T08, plan M09 G): the state machine's moves, a renewal as a new linked version with the
/// uplift, an amendment that records what changed, and a top-up bought once per threshold and period.
/// </summary>
public sealed class AgreementLifecycleCommandsTests
{
    [Theory]
    [InlineData(AgreementStatus.Draft, AgreementAction.Activate, true)]
    [InlineData(AgreementStatus.Draft, AgreementAction.SendForSignature, true)]
    [InlineData(AgreementStatus.PendingSignature, AgreementAction.Sign, true)]
    [InlineData(AgreementStatus.Active, AgreementAction.Suspend, true)]
    [InlineData(AgreementStatus.Paused, AgreementAction.Resume, true)]
    [InlineData(AgreementStatus.Active, AgreementAction.Cancel, true)]
    [InlineData(AgreementStatus.Paused, AgreementAction.Cancel, true)]
    [InlineData(AgreementStatus.Draft, AgreementAction.Suspend, false)]
    [InlineData(AgreementStatus.Canceled, AgreementAction.Activate, false)]
    [InlineData(AgreementStatus.Renewed, AgreementAction.Resume, false)]
    [InlineData(AgreementStatus.Expired, AgreementAction.Activate, false)]
    [InlineData(AgreementStatus.Active, AgreementAction.Sign, false)]
    public void TheStateMachine_AllowsOnlyThePlannedMoves(AgreementStatus from, AgreementAction action, bool allowed)
        => Assert.Equal(allowed, AgreementStates.CanApply(from, action));

    [Fact]
    public async Task AutoRenew_NewVersionWithUplift()
    {
        // Arrange (a year to 30 November 2026 that renews on its own with 5% uplift; today is 16 November, then 2 December)
        await using var kit = await AgreementsTests.Kit.CreateAsync();
        var agreement = await kit.CreateAsync(item =>
        {
            item.Name = "Managed services";
            item.Status = AgreementStatus.Active;
            item.StartDate = new DateOnly(2025, 12, 1);
            item.EndDate = new DateOnly(2026, 11, 30);
            item.Kind = AgreementKinds.RecurringService;
            item.RenewalPolicy = new AgreementRenewalPolicy { AutoRenew = true, UpliftPercent = 5 };
            item.Additions = [new AgreementAddition { Id = "ws", Description = "Workstations", Quantity = 10, UnitPrice = 75m }];
            item.Entitlements = [new AgreementEntitlement { Id = "h", Kind = EntitlementKind.Hours, Amount = 600, Period = EntitlementPeriod.Month, Purchases = [new EntitlementPurchase { Id = "p", Amount = 60, From = new DateOnly(2026, 11, 1), To = new DateOnly(2026, 11, 30) }] }];
        });

        // Act
        var early = await kit.Harness.RunAsync(services => services.GetRequiredService<IAgreementRenewalService>().RenewDueAsync());
        kit.Now = AgreementsTests.Noon.AddDays(16);
        var renewed = await kit.Harness.RunAsync(services => services.GetRequiredService<IAgreementRenewalService>().RenewDueAsync());
        var again = await kit.Harness.RunAsync(services => services.GetRequiredService<IAgreementRenewalService>().RenewDueAsync());
        var (old, renewal) = await kit.Harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IAgreementManager>();
            var previous = await manager.FindByIdAsync(agreement.ItemId);

            return (previous, await manager.FindByIdAsync(previous.RenewedById));
        }, commit: false);

        // Assert
        Assert.Equal((0, 1, 0), (early, renewed, again));
        Assert.Equal(AgreementStatus.Renewed, old.Status);
        Assert.Equal(AgreementStatus.Active, renewal.Status);
        Assert.Equal((2, agreement.ItemId), (renewal.Version, renewal.ParentAgreementId));
        Assert.Equal((new DateOnly(2026, 12, 1), new DateOnly(2027, 11, 30)), (renewal.StartDate, renewal.EndDate));
        Assert.Equal(78.75m, Assert.Single(renewal.Additions).UnitPrice);
        Assert.Empty(Assert.Single(renewal.Entitlements).Purchases);
        Assert.NotEqual(old.Number, renewal.Number);
    }

    [Fact]
    public async Task AnAmendment_RecordsWhatChangedAndWhy_AndASuspendedAgreementResumes()
    {
        // Arrange
        await using var kit = await AgreementsTests.Kit.CreateAsync();
        var agreement = await kit.CreateAsync(item =>
        {
            item.Name = "Retainer";
            item.Status = AgreementStatus.Active;
            item.StartDate = new DateOnly(2026, 1, 1);
            item.Kind = AgreementKinds.Retainer;
        });

        // Act
        var amended = await kit.Harness.RunAsync(services => services.GetRequiredService<IAgreementAmendmentService>().AmendAsync(agreement.ItemId, item => item.Notes = "Covers the branch too", "Branch added"));
        var suspended = await kit.Harness.RunAsync(services => services.GetRequiredService<IAgreementLifecycleService>().ApplyAsync(agreement.ItemId, AgreementAction.Suspend));
        var refused = await kit.Harness.RunAsync(services => services.GetRequiredService<IAgreementLifecycleService>().ApplyAsync(agreement.ItemId, AgreementAction.Suspend));
        var resumed = await kit.Harness.RunAsync(services => services.GetRequiredService<IAgreementLifecycleService>().ApplyAsync(agreement.ItemId, AgreementAction.Resume));
        var amendments = await kit.Harness.RunAsync(services => services.GetRequiredService<IAgreementAmendmentService>().ListAsync(agreement.ItemId), commit: false);

        // Assert
        Assert.True(amended.Succeeded, string.Join(" ", amended.Errors));
        var amendment = Assert.Single(amendments);
        Assert.Equal((1, "Branch added"), (amendment.Sequence, amendment.Reason));
        Assert.Contains(amendment.Changes, change => change.StartsWith("Notes:", StringComparison.Ordinal));
        Assert.True(suspended.Succeeded);
        Assert.False(refused.Succeeded);
        Assert.Equal(AgreementStatus.Active, resumed.Agreement.Status);
    }

    [Fact]
    public async Task TopUp_OncePerThresholdAndPeriod()
    {
        // Arrange (600 minutes a month, top up 120 at 90%; 560 minutes used this month)
        await using var kit = await AgreementsTests.Kit.CreateAsync();
        var agreement = await kit.CreateAsync(item =>
        {
            item.Name = "Block";
            item.Status = AgreementStatus.Active;
            item.StartDate = new DateOnly(2026, 1, 1);
            item.Entitlements = [new AgreementEntitlement { Id = "h", Kind = EntitlementKind.Hours, Amount = 600, Period = EntitlementPeriod.Month, TopUp = new EntitlementTopUp { ThresholdPercent = 90, Amount = 120, ValidMonths = 2 } }];
        });
        kit.Usage.Add((agreement.ItemId, AgreementsTests.Noon.AddDays(-2), 560));

        // Act
        var first = await kit.Harness.RunAsync(async services => await services.GetRequiredService<IAgreementTopUpService>().TopUpDueAsync(await services.GetRequiredService<IAgreementManager>().FindByIdAsync(agreement.ItemId)));
        var second = await kit.Harness.RunAsync(async services => await services.GetRequiredService<IAgreementTopUpService>().TopUpDueAsync(await services.GetRequiredService<IAgreementManager>().FindByIdAsync(agreement.ItemId)));
        var stored = await kit.Harness.RunAsync(async services => await services.GetRequiredService<IAgreementManager>().FindByIdAsync(agreement.ItemId), commit: false);

        // Assert
        Assert.Equal((1, 0), (first, second));
        var purchase = Assert.Single(stored.Entitlements[0].Purchases);
        Assert.Equal((120m, new DateOnly(2026, 11, 16), new DateOnly(2027, 1, 15)), (purchase.Amount, purchase.From, purchase.To));
        Assert.Equal("h:90:2026-11-01", purchase.TopUpKey);
    }

}
