using System.Text.Encodings.Web;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Core.Indexes;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Agreements.Workflows;
using CrestApps.OrchardCore.Numbering;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Modules;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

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
        Assert.Equal((2, agreement.ItemId), (renewal.VersionNumber, renewal.ParentAgreementId));
        Assert.Equal((new DateOnly(2026, 12, 1), new DateOnly(2027, 11, 30)), (renewal.StartDate, renewal.EndDate));
        Assert.Equal(78.75m, Assert.Single(renewal.Additions).UnitPrice);
        Assert.Empty(Assert.Single(renewal.Entitlements).Purchases);
        Assert.NotEqual(old.Number, renewal.Number);
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 1)]
    public async Task CancelingARenewalThatHasNotStarted_TurnsOffTheAutomaticRenewal_UntilStaffTurnItOnAgain(bool turnedOnAgain, int renewals)
    {
        // Arrange (a year to 30 November 2026 that renews on its own, renewed before its end; today is 16 November)
        await using var kit = await AgreementsTests.Kit.CreateAsync();
        var (agreement, renewal) = await RenewEarlyAsync(kit);

        // Act
        var canceled = await kit.Harness.RunAsync(services => services.GetRequiredService<IAgreementLifecycleService>().ApplyAsync(renewal.ItemId, AgreementAction.Cancel));
        var after = await FindAsync(kit, agreement.ItemId);
        var amendment = Assert.Single(await kit.Harness.RunAsync(services => services.GetRequiredService<IAgreementAmendmentService>().ListAsync(agreement.ItemId), commit: false));

        if (turnedOnAgain)
        {
            var turnedOn = await kit.Harness.RunAsync(services => services.GetRequiredService<IAgreementAmendmentService>().AmendAsync(agreement.ItemId, item => item.RenewalPolicy.AutoRenew = true, "The customer stays"));
            Assert.True(turnedOn.Succeeded, string.Join(" ", turnedOn.Errors));
        }

        kit.Now = AgreementsTests.Noon.AddDays(16);
        var made = await kit.Harness.RunAsync(services => services.GetRequiredService<IAgreementRenewalService>().RenewDueAsync());
        await kit.RunLifecycleAsync();
        var ended = await FindAsync(kit, agreement.ItemId);

        // Assert
        Assert.True(canceled.Succeeded, string.Join(" ", canceled.Errors));
        Assert.Equal((AgreementStatus.Active, false, null), (after.Status, after.RenewalPolicy.AutoRenew, after.RenewedById));
        Assert.Equal(12, after.RenewalPolicy.TermMonths);
        Assert.Contains($"Its renewal {renewal.Number} was canceled before it started", amendment.Reason, StringComparison.Ordinal);
        Assert.Contains(amendment.Changes, change => change.StartsWith("RenewalPolicy: AutoRenew", StringComparison.Ordinal));
        Assert.Equal(renewals, made);
        Assert.Equal(turnedOnAgain ? AgreementStatus.Renewed : AgreementStatus.Expired, ended.Status);
    }

    [Fact]
    public async Task TheWorkflowTaskThatCancelsARenewal_SaysThatTheAgreementNoLongerRenews()
    {
        // Arrange
        await using var kit = await AgreementsTests.Kit.CreateAsync();
        var (agreement, renewal) = await RenewEarlyAsync(kit);
        var expressions = new Mock<IWorkflowExpressionEvaluator>();
        expressions.Setup(evaluator => evaluator.EvaluateAsync(It.IsAny<WorkflowExpression<string>>(), It.IsAny<WorkflowExecutionContext>(), It.IsAny<TextEncoder>()))
            .ReturnsAsync((WorkflowExpression<string> expression, WorkflowExecutionContext _, TextEncoder _) => expression.Expression);
        var context = new WorkflowExecutionContext(new WorkflowType { WorkflowTypeId = "t1" }, new Workflow { WorkflowId = "w1" }, new Dictionary<string, object>(), new Dictionary<string, object>(), new Dictionary<string, object>(), [], null, []);

        // Act
        var result = await kit.Harness.RunAsync(services => new ChangeAgreementStatusTask(services.GetRequiredService<IAgreementLifecycleService>(), services, expressions.Object, new PassThroughStringLocalizer<ChangeAgreementStatusTask>())
        {
            AgreementId = renewal.ItemId,
            Action = nameof(AgreementAction.Cancel),
        }.ExecuteAsync(context, null));

        // Assert
        Assert.Equal(["Done"], result.Outcomes);
        Assert.Equal(renewal.ItemId, context.LastResult);
        Assert.Equal(agreement.ItemId, context.Output.TryGetValue("NoLongerRenewsId", out var id) ? id : null);
        Assert.StartsWith($"The agreement {agreement.Number} no longer renews on its own", Assert.IsType<string>(context.Output["Message"]), StringComparison.Ordinal);
    }

    private static async Task<(Agreement Agreement, Agreement Renewal)> RenewEarlyAsync(AgreementsTests.Kit kit)
    {
        var agreement = await kit.CreateAsync(item =>
        {
            item.Name = "Managed services";
            item.Status = AgreementStatus.Active;
            item.StartDate = new DateOnly(2025, 12, 1);
            item.EndDate = new DateOnly(2026, 11, 30);
            item.RenewalPolicy = new AgreementRenewalPolicy { AutoRenew = true, TermMonths = 12 };
        });
        var renewed = await kit.Harness.RunAsync(services => services.GetRequiredService<IAgreementRenewalService>().RenewAsync(agreement.ItemId));
        Assert.True(renewed.Succeeded, string.Join(" ", renewed.Errors));

        return (agreement, renewed.Created);
    }

    [Fact]
    public async Task AnAmendment_RecordsWhatChangedAndWhy_AndASuspendedAgreementResumes()
    {
        // Arrange
        await using var kit = await AgreementsTests.Kit.CreateAsync(services => services.AddAgreementBilling(billing => billing.MoneyEntitlements = true));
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
        Assert.Equal($"{agreement.ItemId}:h:90:2026-11-01", purchase.TopUpKey);
    }

    [Fact]
    public async Task EarlyRenewal_KeepsTheAgreementInForceUntilItsEnd()
    {
        // Arrange (a year to 30 November 2026, renewed by hand on 16 November)
        await using var kit = await AgreementsTests.Kit.CreateAsync();
        var agreement = await kit.CreateAsync(item =>
        {
            item.Name = "Managed services";
            item.Status = AgreementStatus.Active;
            item.AccountId = "contoso";
            item.StartDate = new DateOnly(2025, 12, 1);
            item.EndDate = new DateOnly(2026, 11, 30);
            item.Kind = AgreementKinds.RecurringService;
        });

        // Act: renew, look at the account on the 20th, then run the lifecycle on 2 December and look again.
        var renewed = await kit.Harness.RunAsync(services => services.GetRequiredService<IAgreementRenewalService>().RenewAsync(agreement.ItemId));
        var again = await kit.Harness.RunAsync(services => services.GetRequiredService<IAgreementRenewalService>().RenewAsync(agreement.ItemId));
        var before = await kit.Harness.RunAsync(services => services.GetRequiredService<IAgreementBalanceService>().ListInForceAsync("contoso", new DateOnly(2026, 11, 20)), commit: false);
        kit.Now = AgreementsTests.Noon.AddDays(16);
        await kit.RunLifecycleAsync();
        var after = await kit.Harness.RunAsync(services => services.GetRequiredService<IAgreementBalanceService>().ListInForceAsync("contoso", new DateOnly(2026, 12, 2)), commit: false);
        var old = await kit.Harness.RunAsync(services => services.GetRequiredService<IAgreementManager>().FindByIdAsync(agreement.ItemId).AsTask(), commit: false);

        // Assert: in force until its end, then Renewed with the renewal in force; renewed once.
        Assert.True(renewed.Succeeded, string.Join(" ", renewed.Errors));
        Assert.False(again.Succeeded);
        Assert.Equal([agreement.ItemId], before.Select(item => item.ItemId));
        Assert.Equal([renewed.Created.ItemId], after.Select(item => item.ItemId));
        Assert.Equal((AgreementStatus.Renewed, renewed.Created.ItemId), (old.Status, old.RenewedById));
    }

    [Fact]
    public async Task AFailedTopUpCharge_GrantsNothing_AndIsTriedOncePerPeriod()
    {
        // Arrange (600 minutes a month, top up 120 for 300.00 at 90%; 560 minutes used; the charge is declined)
        var failures = new List<string>();
        var charger = new Mock<IAgreementTopUpCharger>();
        charger.Setup(value => value.ChargeAsync(It.IsAny<Agreement>(), It.IsAny<AgreementEntitlement>(), It.IsAny<EntitlementPurchase>(), It.IsAny<decimal>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("The card was declined.");
        var observer = new Mock<IAgreementObserver>();
        observer.Setup(value => value.OnTopUpFailedAsync(It.IsAny<Agreement>(), It.IsAny<AgreementEntitlement>(), It.IsAny<EntitlementPurchase>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback((Agreement _, AgreementEntitlement _, EntitlementPurchase _, string reason, CancellationToken _) => failures.Add(reason))
            .Returns(Task.CompletedTask);

        await using var kit = await AgreementsTests.Kit.CreateAsync(services => services
            .AddAgreementBilling(billing => billing.PricedTopUps = true)
            .AddSingleton(charger.Object)
            .AddSingleton(observer.Object));
        var agreement = await kit.CreateAsync(item =>
        {
            item.Name = "Block";
            item.Status = AgreementStatus.Active;
            item.StartDate = new DateOnly(2026, 1, 1);
            item.Entitlements = [new AgreementEntitlement { Id = "h", Kind = EntitlementKind.Hours, Amount = 600, Period = EntitlementPeriod.Month, TopUp = new EntitlementTopUp { ThresholdPercent = 90, Amount = 120, ValidMonths = 1, Price = 300m } }];
        });
        kit.Usage.Add((agreement.ItemId, AgreementsTests.Noon.AddDays(-2), 560));

        // Act: a manual top-up, then the automatic one twice.
        var manual = await kit.Harness.RunAsync(services => services.GetRequiredService<IAgreementTopUpService>().TopUpAsync(agreement.ItemId, "h", "request-1"));
        var first = await kit.Harness.RunAsync(async services => await services.GetRequiredService<IAgreementTopUpService>().TopUpDueAsync(await services.GetRequiredService<IAgreementManager>().FindByIdAsync(agreement.ItemId)));
        var second = await kit.Harness.RunAsync(async services => await services.GetRequiredService<IAgreementTopUpService>().TopUpDueAsync(await services.GetRequiredService<IAgreementManager>().FindByIdAsync(agreement.ItemId)));
        var stored = await kit.Harness.RunAsync(async services => await services.GetRequiredService<IAgreementManager>().FindByIdAsync(agreement.ItemId), commit: false);

        // Assert: nothing granted; the automatic top-up failed once and isn't tried again this period.
        Assert.False(manual.Succeeded);
        Assert.Equal((0, 0), (first, second));
        Assert.Empty(stored.Entitlements[0].Purchases);
        Assert.Equal(["The card was declined.", "The card was declined."], failures);
    }

    [Fact]
    public async Task TheSameTopUpRequest_IsBoughtOnce()
    {
        // Arrange
        var charged = new List<string>();
        var charger = new Mock<IAgreementTopUpCharger>();
        charger.Setup(value => value.ChargeAsync(It.IsAny<Agreement>(), It.IsAny<AgreementEntitlement>(), It.IsAny<EntitlementPurchase>(), It.IsAny<decimal>(), It.IsAny<CancellationToken>()))
            .Callback((Agreement _, AgreementEntitlement _, EntitlementPurchase purchase, decimal _, CancellationToken _) => charged.Add(purchase.Id))
            .ReturnsAsync((string)null);
        await using var kit = await AgreementsTests.Kit.CreateAsync(services => services
            .AddAgreementBilling(billing => billing.PricedTopUps = true)
            .AddSingleton(charger.Object));
        var agreement = await kit.CreateAsync(item =>
        {
            item.Name = "Block";
            item.Status = AgreementStatus.Active;
            item.StartDate = new DateOnly(2026, 1, 1);
            item.Entitlements = [new AgreementEntitlement { Id = "h", Kind = EntitlementKind.Hours, Amount = 600, Period = EntitlementPeriod.Month, TopUp = new EntitlementTopUp { ThresholdPercent = 90, Amount = 120, ValidMonths = 1, Price = 300m } }];
        });
        Task<AgreementCommandResult> BuyAsync(string requestId)
            => kit.Harness.RunAsync(services => services.GetRequiredService<IAgreementTopUpService>().TopUpAsync(agreement.ItemId, "h", requestId));

        // Act: the second is the first one again, as after a lost answer.
        AgreementCommandResult[] results = [await BuyAsync("request-1"), await BuyAsync("request-1"), await BuyAsync("request-2")];
        var unnamed = await BuyAsync(" ");
        var stored = await FindAsync(kit, agreement.ItemId);

        // Assert
        Assert.All(results, result => Assert.True(result.Succeeded, string.Join(" ", result.Errors)));
        Assert.False(unnamed.Succeeded);
        Assert.Equal(["request-1", "request-2"], charged);
        Assert.Equal(["request-1", "request-2"], stored.Entitlements[0].Purchases.Select(purchase => purchase.Id));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CancelingARenewedAgreement_CancelsItsRenewal_UnlessThatStarted(bool started)
    {
        // Arrange (a year to 30 November 2026, renewed on 16 November; the task hasn't run since when the renewal started)
        var moves = new List<(string Id, AgreementStatus To)>();
        var observer = new Mock<IAgreementObserver>();
        observer.Setup(value => value.OnStatusChangedAsync(It.IsAny<Agreement>(), It.IsAny<AgreementStatus>(), It.IsAny<AgreementStatus>(), It.IsAny<CancellationToken>()))
            .Callback((Agreement moved, AgreementStatus _, AgreementStatus to, CancellationToken _) => moves.Add((moved.ItemId, to)))
            .Returns(Task.CompletedTask);
        await using var kit = await AgreementsTests.Kit.CreateAsync(services => services.AddSingleton(observer.Object));
        var agreement = await CreateYearAsync(kit);
        var renewed = await kit.Harness.RunAsync(services => services.GetRequiredService<IAgreementRenewalService>().RenewAsync(agreement.ItemId));
        kit.Now = started ? AgreementsTests.Noon.AddDays(16) : kit.Now;

        // Act
        var canceled = await kit.Harness.RunAsync(services => services.GetRequiredService<IAgreementLifecycleService>().ApplyAsync(agreement.ItemId, AgreementAction.Cancel));
        var renewal = await FindAsync(kit, renewed.Created.ItemId);

        // Assert
        Assert.True(canceled.Succeeded, string.Join(" ", canceled.Errors));
        Assert.Equal(AgreementStatus.Canceled, (await FindAsync(kit, agreement.ItemId)).Status);
        Assert.Equal((started ? AgreementStatus.Active : AgreementStatus.Canceled, started), (renewal.Status, renewal.CanceledUtc is null));
        Assert.Equal(started ? [agreement.ItemId] : new[] { agreement.ItemId, renewal.ItemId }, moves.Where(move => move.To == AgreementStatus.Canceled).Select(move => move.Id));
    }

    [Fact]
    public async Task ARenewedAgreement_KeepsItsEnd_AndTellsNobodyOfIt()
    {
        // Arrange
        await using var kit = await AgreementsTests.Kit.CreateAsync();
        var agreement = await CreateYearAsync(kit);
        await kit.Harness.RunAsync(services => services.GetRequiredService<IAgreementRenewalService>().RenewAsync(agreement.ItemId));

        // Act: the end is 14 days away, within the notice.
        await kit.RunLifecycleAsync();
        var moved = await kit.Harness.RunAsync(services => services.GetRequiredService<IAgreementAmendmentService>().AmendAsync(agreement.ItemId, item => item.EndDate = new DateOnly(2026, 12, 31), "Longer"));

        // Assert
        Assert.DoesNotContain("Expiring", kit.Told);
        Assert.Contains("was renewed", Assert.Single(moved.Errors), StringComparison.Ordinal);
        Assert.Equal(new DateOnly(2026, 11, 30), (await FindAsync(kit, agreement.ItemId)).EndDate);
    }

    [Fact]
    public async Task ANewEnd_IsToldOfAgain_HoweverItWasChanged()
    {
        // Arrange: told of its end on 30 November.
        await using var kit = await AgreementsTests.Kit.CreateAsync();
        var agreement = await CreateYearAsync(kit);
        await kit.RunLifecycleAsync();

        // Act: amended, not saved in the editor.
        await kit.Harness.RunAsync(services => services.GetRequiredService<IAgreementAmendmentService>().AmendAsync(agreement.ItemId, item => item.EndDate = new DateOnly(2026, 12, 5), "A few days more"));
        await kit.RunLifecycleAsync();
        await kit.RunLifecycleAsync();

        // Assert
        Assert.Equal(["Expiring", "Expiring"], kit.Told);
    }

    [Fact]
    public async Task AnAutoRenewalThatHitsAConflict_IsTriedAgain_AndTheAgreementStaysInForce()
    {
        // Arrange: someone saves a note while the renewal takes its number, the first time.
        AgreementsTests.Kit kit = null;
        string agreementId = null;
        var interruptions = 0;
        var numbers = new InterruptedNumberSequence(async () =>
        {
            if (agreementId is null || interruptions++ > 0)
            {
                return;
            }

            await kit.Harness.RunAsync(async services =>
            {
                var manager = services.GetRequiredService<IAgreementManager>();
                var edited = await manager.FindByIdAsync(agreementId);
                edited.Notes = "Call first";
                await manager.UpdateAsync(edited);
            });
        });
        kit = await AgreementsTests.Kit.CreateAsync(services => services.AddSingleton<INumberSequence>(numbers));
        await using var owner = kit;
        agreementId = (await kit.CreateAsync(item =>
        {
            item.Name = "Managed services";
            item.Status = AgreementStatus.Active;
            item.StartDate = new DateOnly(2025, 12, 1);
            item.EndDate = new DateOnly(2026, 11, 30);
            item.RenewalPolicy = new AgreementRenewalPolicy { AutoRenew = true };
        })).ItemId;
        kit.Now = AgreementsTests.Noon.AddDays(16);

        // Act
        await kit.RunLifecycleAsync();
        var interrupted = await FindAsync(kit, agreementId);
        await kit.RunLifecycleAsync();
        var renewed = await FindAsync(kit, agreementId);

        // Assert
        Assert.True(interruptions > 0);
        Assert.Equal((AgreementStatus.Active, null), (interrupted.Status, interrupted.RenewedById));
        Assert.Equal((AgreementStatus.Renewed, "Call first"), (renewed.Status, renewed.Notes));
        Assert.NotNull(renewed.RenewedById);
    }

    [Theory]
    [InlineData(true, AgreementStatus.Active)]
    [InlineData(false, AgreementStatus.Expired)]
    public async Task AnAutoRenewalThatFails_ExpiresTheAgreement_OnlyWhenItCantSucceedLater(bool canRetry, AgreementStatus expected)
    {
        // Arrange
        var renewals = new Mock<IAgreementRenewalService>();
        renewals.Setup(service => service.RenewAsync(It.IsAny<string>(), It.IsAny<decimal?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AgreementCommandResult { CanRetry = canRetry }.Fail("Not now."));
        await using var kit = await AgreementsTests.Kit.CreateAsync(services => services.AddSingleton(renewals.Object));
        var agreement = await kit.CreateAsync(item =>
        {
            item.Name = "Managed services";
            item.Status = AgreementStatus.Active;
            item.StartDate = new DateOnly(2025, 12, 1);
            item.EndDate = new DateOnly(2026, 11, 30);
            item.RenewalPolicy = new AgreementRenewalPolicy { AutoRenew = true };
        });
        kit.Now = AgreementsTests.Noon.AddDays(16);

        // Act
        await kit.RunLifecycleAsync();

        // Assert
        Assert.Equal(expected, (await FindAsync(kit, agreement.ItemId)).Status);
    }

    [Fact]
    public async Task CancelingOnlyTheRenewal_LetsTheAgreementBeRenewedAgain()
    {
        // Arrange
        await using var kit = await AgreementsTests.Kit.CreateAsync();
        var agreement = await CreateYearAsync(kit);
        Task<AgreementCommandResult> RenewAsync() => kit.Harness.RunAsync(services => services.GetRequiredService<IAgreementRenewalService>().RenewAsync(agreement.ItemId));
        var first = await RenewAsync();

        // Act
        var canceled = await kit.Harness.RunAsync(services => services.GetRequiredService<IAgreementLifecycleService>().ApplyAsync(first.Created.ItemId, AgreementAction.Cancel));
        var freed = await FindAsync(kit, agreement.ItemId);
        var second = await RenewAsync();

        // Assert
        Assert.True(canceled.Succeeded, string.Join(" ", canceled.Errors));
        Assert.Equal((AgreementStatus.Active, null), (freed.Status, freed.RenewedById));
        Assert.True(second.Succeeded, string.Join(" ", second.Errors));
        Assert.Equal(second.Created.ItemId, (await FindAsync(kit, agreement.ItemId)).RenewedById);
    }

    [Theory]
    [InlineData(null, 5, true)]
    [InlineData(120, -100, true)]
    [InlineData(1, 100, true)]
    [InlineData(0, 5, false)]
    [InlineData(-12, 5, false)]
    [InlineData(121, 5, false)]
    [InlineData(12, 101, false)]
    [InlineData(12, -101, false)]
    public async Task TheRenewalPolicy_HasATermAndAnUpliftWithinBounds(int? months, int uplift, bool allowed)
    {
        // Arrange
        await using var kit = await AgreementsTests.Kit.CreateAsync();

        // Act
        var validation = await kit.Harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IAgreementManager>();
            var agreement = await manager.NewAsync();
            agreement.Name = "Managed services";
            agreement.RenewalPolicy = new AgreementRenewalPolicy { TermMonths = months, UpliftPercent = uplift };

            return await manager.ValidateAsync(agreement);
        }, commit: false);

        // Assert
        Assert.Equal(allowed ? [] : new[] { nameof(Agreement.RenewalPolicy) }, validation.Errors.SelectMany(error => error.MemberNames));
    }

    [Theory]
    [InlineData("2026-11-30", false)]
    [InlineData("2026-12-01", true)]
    public async Task ARenewal_StartsAfterTheAgreementItRenewsEnds(string start, bool allowed)
    {
        // Arrange: a year to 30 November.
        await using var kit = await AgreementsTests.Kit.CreateAsync();
        var parent = await CreateYearAsync(kit);

        // Act
        var validation = await kit.Harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IAgreementManager>();
            var agreement = await manager.NewAsync();
            agreement.Name = "Managed services";
            agreement.ParentAgreementId = parent.ItemId;
            agreement.StartDate = DateOnly.ParseExact(start, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

            return await manager.ValidateAsync(agreement);
        }, commit: false);

        // Assert
        Assert.Equal(allowed ? [] : new[] { nameof(Agreement.StartDate) }, validation.Errors.SelectMany(error => error.MemberNames));
    }

    private sealed class InterruptedNumberSequence(Func<Task> interrupt) : INumberSequence
    {
        private readonly InMemoryNumberSequence _numbers = new();

        public async Task<long> NextAsync(string series, NumberSequenceOptions options = null, CancellationToken cancellationToken = default)
        {
            await interrupt();

            return await _numbers.NextAsync(series, options, cancellationToken);
        }

        public Task<long?> GetLastAsync(string series, CancellationToken cancellationToken = default)
            => _numbers.GetLastAsync(series, cancellationToken);

        public Task SetNextAsync(string series, long next, CancellationToken cancellationToken = default)
            => _numbers.SetNextAsync(series, next, cancellationToken);
    }

    private static Task<Agreement> CreateYearAsync(AgreementsTests.Kit kit)
        => kit.CreateAsync(item =>
        {
            item.Name = "Managed services";
            item.Status = AgreementStatus.Active;
            item.StartDate = new DateOnly(2025, 12, 1);
            item.EndDate = new DateOnly(2026, 11, 30);
            item.ExpiringNoticeDays = 30;
        });

    private static Task<Agreement> FindAsync(AgreementsTests.Kit kit, string id)
        => kit.Harness.RunAsync(services => services.GetRequiredService<IAgreementManager>().FindByIdAsync(id).AsTask(), commit: false);
}
