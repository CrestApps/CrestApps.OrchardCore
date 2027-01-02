using System.Security.Claims;
using CrestApps.Core;
using CrestApps.OrchardCore.Accounts.Services;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Drivers;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Reports;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Agreements.ViewModels;
using CrestApps.OrchardCore.Core.Validation;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Modules.Reports.Designer;
using CrestApps.OrchardCore.Tickets.Agreements;
using CrestApps.OrchardCore.Tickets.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.DataSources;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Security;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Agreements;

/// <summary>
/// Someone who may not see the money of agreements reads what an amendment changed without prices, and saves an agreement
/// without changing them.
/// </summary>
public sealed class AgreementMoneyTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SavingTheEntitlements_KeepsThePricesOfSomeoneWhoCantSeeThem(bool seesMoney)
    {
        // Arrange
        var agreement = new Agreement
        {
            ItemId = "a1",
            Entitlements =
            [
                new AgreementEntitlement
                {
                    Id = "h",
                    Kind = EntitlementKind.Hours,
                    Amount = 600,
                    Period = EntitlementPeriod.Month,
                    OverageRate = 150m,
                    TopUp = new EntitlementTopUp { ThresholdPercent = 90, Amount = 120, ValidMonths = 1, Price = 300m },
                },
            ],
        };
        await using var kit = await CreateKitAsync(seesMoney);

        // Act: twelve hours instead of ten, and other prices, which the page doesn't offer to someone who can't see them.
        await kit.Harness.RunAsync(
            services => ((IDisplayDriver<Agreement>)ActivatorUtilities.CreateInstance<AgreementEntitlementsDisplayDriver>(services)).UpdateEditorAsync(agreement, BoundFormUpdateModel.CreateContext(
                ("AgreementEntitlements.Rows.Index", "0"),
                ("AgreementEntitlements.Rows[0].Id", "h"),
                ("AgreementEntitlements.Rows[0].Kind", "Hours"),
                ("AgreementEntitlements.Rows[0].Amount", "12"),
                ("AgreementEntitlements.Rows[0].Period", "Month"),
                ("AgreementEntitlements.Rows[0].TopUpEnabled", "true"),
                ("AgreementEntitlements.Rows[0].TopUpThresholdPercent", "80"),
                ("AgreementEntitlements.Rows[0].TopUpAmount", "2"),
                ("AgreementEntitlements.Rows[0].TopUpValidMonths", "1"),
                ("AgreementEntitlements.Rows[0].TopUpPrice", "310"),
                ("AgreementEntitlements.Rows[0].OverageRate", "160"))),
            commit: false);

        // Assert
        var entitlement = Assert.Single(agreement.Entitlements);
        Assert.Equal((720m, 80), (entitlement.Amount, entitlement.TopUp.ThresholdPercent));
        Assert.Equal(seesMoney ? (160m, 310m) : (150m, 300m), (entitlement.OverageRate, entitlement.TopUp.Price));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SavingTheMilestones_KeepsTheAmountsOfSomeoneWhoCantSeeThem(bool seesMoney)
    {
        // Arrange
        var agreement = new Agreement { ItemId = "a1", Milestones = [new AgreementMilestone { Id = "m", Name = "Go live", Amount = 5000m }] };
        await using var kit = await CreateKitAsync(seesMoney);

        // Act
        await kit.Harness.RunAsync(
            services => ((IDisplayDriver<Agreement>)ActivatorUtilities.CreateInstance<AgreementLifecycleDisplayDriver>(services)).UpdateEditorAsync(agreement, BoundFormUpdateModel.CreateContext(
                ("AgreementLifecycle.Milestones.Index", "0"),
                ("AgreementLifecycle.Milestones[0].Id", "m"),
                ("AgreementLifecycle.Milestones[0].Name", "Launch"),
                ("AgreementLifecycle.Milestones[0].Amount", "1"),
                ("AgreementLifecycle.Milestones.Index", "1"),
                ("AgreementLifecycle.Milestones[1].IsNew", "true"),
                ("AgreementLifecycle.Milestones[1].Name", "Hand over"),
                ("AgreementLifecycle.Milestones[1].Amount", "2"))),
            commit: false);

        // Assert: a new milestone needs an amount, so only someone who sees them adds one.
        Assert.Equal(seesMoney ? ["Launch 1", "Hand over 2"] : ["Launch 5000"], agreement.Milestones.Select(milestone => $"{milestone.Name} {milestone.Amount:0}"));
    }

    // Someone who can't see a price couldn't enter it again, so no change of theirs may drop it.
    [Theory]
    [InlineData(false, "Hours", false, false)]
    [InlineData(false, "Incidents", true, false)]
    [InlineData(false, "Unlimited", true, false)]
    [InlineData(false, "Hours", true, true)]
    [InlineData(true, "Hours", false, false)]
    [InlineData(true, "Incidents", true, false)]
    [InlineData(true, "Hours", true, true)]
    public async Task AChangeThatWouldDropAPrice_IsRefused_ForSomeoneWhoCantSeeIt(bool seesMoney, string kind, bool topsUp, bool removes)
    {
        // Arrange
        var agreement = new Agreement { ItemId = "a1", Entitlements = [PricedHours()] };
        await using var kit = await CreateKitAsync(seesMoney);
        var context = BoundFormUpdateModel.CreateContext(removes
            ? []
            :
            [
                ("AgreementEntitlements.Rows.Index", "0"),
                ("AgreementEntitlements.Rows[0].Id", "h"),
                ("AgreementEntitlements.Rows[0].Kind", kind),
                ("AgreementEntitlements.Rows[0].Amount", "10"),
                ("AgreementEntitlements.Rows[0].Period", "Month"),
                ("AgreementEntitlements.Rows[0].TopUpEnabled", topsUp ? "true" : "false"),
                ("AgreementEntitlements.Rows[0].TopUpThresholdPercent", "90"),
                ("AgreementEntitlements.Rows[0].TopUpAmount", "2"),
                ("AgreementEntitlements.Rows[0].TopUpValidMonths", "1"),
            ]);

        // Act
        await kit.Harness.RunAsync(
            services => ((IDisplayDriver<Agreement>)ActivatorUtilities.CreateInstance<AgreementEntitlementsDisplayDriver>(services)).UpdateEditorAsync(agreement, context),
            commit: false);

        // Assert
        Assert.Equal(seesMoney, context.Updater.ModelState.IsValid);

        if (!seesMoney)
        {
            var entitlement = Assert.Single(agreement.Entitlements);
            Assert.Equal((EntitlementKind.Hours, 150m, 300m), (entitlement.Kind, entitlement.OverageRate, entitlement.TopUp.Price));
        }
    }

    // An entitlement without a price is theirs to change.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnEntitlementWithoutAPrice_CanBeChangedAndRemoved_BySomeoneWhoCantSeePrices(bool removes)
    {
        // Arrange
        var agreement = new Agreement { ItemId = "a1", Entitlements = [new AgreementEntitlement { Id = "h", Kind = EntitlementKind.Hours, Amount = 600, Period = EntitlementPeriod.Month, TopUp = new EntitlementTopUp { ThresholdPercent = 90, Amount = 120, ValidMonths = 1 } }] };
        await using var kit = await CreateKitAsync(seesMoney: false);
        var context = BoundFormUpdateModel.CreateContext(removes
            ? []
            :
            [
                ("AgreementEntitlements.Rows.Index", "0"),
                ("AgreementEntitlements.Rows[0].Id", "h"),
                ("AgreementEntitlements.Rows[0].Kind", "Incidents"),
                ("AgreementEntitlements.Rows[0].Amount", "3"),
                ("AgreementEntitlements.Rows[0].Period", "Month"),
            ]);

        // Act
        await kit.Harness.RunAsync(
            services => ((IDisplayDriver<Agreement>)ActivatorUtilities.CreateInstance<AgreementEntitlementsDisplayDriver>(services)).UpdateEditorAsync(agreement, context),
            commit: false);

        // Assert
        Assert.True(context.Updater.ModelState.IsValid);
        Assert.Equal(removes ? [] : [EntitlementKind.Incidents], agreement.Entitlements.Select(entitlement => entitlement.Kind));
    }

    // A new agreement, from a type or a copy, loses nothing stored: its prices stay where they came from.
    [Fact]
    public async Task ANewAgreement_CanDropWhatItWasFilledWith_BySomeoneWhoCantSeePrices()
    {
        // Arrange
        var agreement = new Agreement { ItemId = "a1", Entitlements = [PricedHours()], Milestones = [new AgreementMilestone { Id = "m", Name = "Go live", Amount = 5000m }] };
        await using var kit = await CreateKitAsync(seesMoney: false);
        var context = BoundFormUpdateModel.CreateNewContext();

        // Act
        await kit.Harness.RunAsync(
            async services =>
            {
                await ((IDisplayDriver<Agreement>)ActivatorUtilities.CreateInstance<AgreementEntitlementsDisplayDriver>(services)).UpdateEditorAsync(agreement, context);

                return await ((IDisplayDriver<Agreement>)ActivatorUtilities.CreateInstance<AgreementLifecycleDisplayDriver>(services)).UpdateEditorAsync(agreement, context);
            },
            commit: false);

        // Assert
        Assert.True(context.Updater.ModelState.IsValid);
        Assert.Empty(agreement.Entitlements);
        Assert.Empty(agreement.Milestones);
    }

    // An import can leave a rate on a kind that has none, which nobody is billed by and no save keeps.
    [Fact]
    public async Task ARateLeftOnAKindThatHasNone_DoesntBlockASave()
    {
        // Arrange
        var agreement = new Agreement { ItemId = "a1", Entitlements = [new AgreementEntitlement { Id = "h", Kind = EntitlementKind.Incidents, Amount = 3, Period = EntitlementPeriod.Month, OverageRate = 150m }] };
        await using var kit = await CreateKitAsync(seesMoney: false);
        var context = BoundFormUpdateModel.CreateContext(
            ("AgreementEntitlements.Rows.Index", "0"),
            ("AgreementEntitlements.Rows[0].Id", "h"),
            ("AgreementEntitlements.Rows[0].Kind", "Incidents"),
            ("AgreementEntitlements.Rows[0].Amount", "4"),
            ("AgreementEntitlements.Rows[0].Period", "Month"));

        // Act
        await kit.Harness.RunAsync(
            services => ((IDisplayDriver<Agreement>)ActivatorUtilities.CreateInstance<AgreementEntitlementsDisplayDriver>(services)).UpdateEditorAsync(agreement, context),
            commit: false);

        // Assert
        Assert.True(context.Updater.ModelState.IsValid);
        Assert.Equal(4m, Assert.Single(agreement.Entitlements).Amount);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RemovingAMilestoneWithAnAmount_IsRefused_ForSomeoneWhoCantSeeIt(bool seesMoney)
    {
        // Arrange
        var agreement = new Agreement { ItemId = "a1", Milestones = [new AgreementMilestone { Id = "m", Name = "Go live", Amount = 5000m }] };
        await using var kit = await CreateKitAsync(seesMoney);
        var context = BoundFormUpdateModel.CreateContext();

        // Act
        await kit.Harness.RunAsync(
            services => ((IDisplayDriver<Agreement>)ActivatorUtilities.CreateInstance<AgreementLifecycleDisplayDriver>(services)).UpdateEditorAsync(agreement, context),
            commit: false);

        // Assert
        Assert.Equal(seesMoney, context.Updater.ModelState.IsValid);
        Assert.Equal(seesMoney ? 0 : 1, agreement.Milestones.Count);
    }

    [Theory]
    [InlineData("0", 0)]
    [InlineData("", null)]
    public async Task AnOverageRateOfZero_StaysZero_AndAnEmptyOneIsNone(string posted, int? expected)
    {
        // Arrange
        var agreement = new Agreement { ItemId = "a1", Entitlements = [new AgreementEntitlement { Id = "h", Name = "Support hours", Kind = EntitlementKind.Hours, Amount = 600, Period = EntitlementPeriod.Month, OverageRate = 150m }] };
        await using var kit = await CreateKitAsync(seesMoney: true);

        // Act
        await kit.Harness.RunAsync(
            services => ((IDisplayDriver<Agreement>)ActivatorUtilities.CreateInstance<AgreementEntitlementsDisplayDriver>(services)).UpdateEditorAsync(agreement, BoundFormUpdateModel.CreateContext(
                ("AgreementEntitlements.Rows.Index", "0"),
                ("AgreementEntitlements.Rows[0].Id", "h"),
                ("AgreementEntitlements.Rows[0].Name", "Support hours"),
                ("AgreementEntitlements.Rows[0].Kind", "Hours"),
                ("AgreementEntitlements.Rows[0].Amount", "10"),
                ("AgreementEntitlements.Rows[0].Period", "Month"),
                ("AgreementEntitlements.Rows[0].OverageRate", posted))),
            commit: false);

        // Assert
        Assert.Equal((decimal?)expected, Assert.Single(agreement.Entitlements).OverageRate);
    }

    // The page says why an agreement in force changes, and from which day.
    [Theory]
    [InlineData("Agreed in October", "2026-10-01", true, null)]
    [InlineData("Agreed in October", "", true, null)]
    [InlineData("Agreed in October", "2026-10-01", false, null)]
    [InlineData("Agreed in October", "", false, null)]
    [InlineData("", "2026-10-01", true, nameof(AgreementAmendmentViewModel.Reason))]
    [InlineData("Later", "2027-10-01", true, nameof(AgreementAmendmentViewModel.EffectiveDate))]
    public async Task AChangeMadeInTheEditor_SaysWhyAndFromWhen(string reason, string day, bool changesTerms, string invalid)
    {
        // Arrange
        await using var kit = await CreateKitAsync(seesMoney: true);
        var agreement = await kit.CreateAsync(item =>
        {
            item.Name = "Support";
            item.Status = AgreementStatus.Active;
            item.StartDate = new DateOnly(2026, 9, 1);
        });
        var context = BoundFormUpdateModel.CreateContext(
            ("AgreementLifecycle.AutoRenew", changesTerms ? "true" : "false"),
            ("Agreement.Reason", reason),
            ("Agreement.EffectiveDate", day));

        // Act
        var amendments = await kit.Harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IAgreementManager>();
            var edited = await manager.FindByIdAsync(agreement.ItemId, TestContext.Current.CancellationToken);
            await ((IDisplayDriver<Agreement>)ActivatorUtilities.CreateInstance<AgreementLifecycleDisplayDriver>(services)).UpdateEditorAsync(edited, context);
            await ((IDisplayDriver<Agreement>)ActivatorUtilities.CreateInstance<AgreementAmendmentDisplayDriver>(services)).UpdateEditorAsync(edited, context);

            // As the page does: the rules are the agreement's own, and are shown next to the fields.
            if (await CatalogEntryValidation.ValidateAsync(manager, edited, context.Updater, nameof(Agreement), TestContext.Current.CancellationToken))
            {
                await manager.UpdateAsync(edited, cancellationToken: TestContext.Current.CancellationToken);
                await services.GetRequiredService<ISession>().SaveChangesAsync(TestContext.Current.CancellationToken);
            }

            return await services.GetRequiredService<IAgreementAmendmentService>().ListAsync(agreement.ItemId, TestContext.Current.CancellationToken);
        });

        // Assert
        if (invalid is not null)
        {
            Assert.Equal($"Agreement.{invalid}", Assert.Single(context.Updater.ModelState, entry => entry.Value.Errors.Count > 0).Key);
            Assert.Empty(amendments);

            return;
        }

        var amendment = Assert.Single(amendments);
        Assert.Equal(reason, amendment.Reason);
        Assert.Equal(day.Length == 0 ? DateOnly.FromDateTime(kit.Now) : new DateOnly(2026, 10, 1), amendment.EffectiveDate);
    }

    // A tool or another module amends by the same rules.
    [Theory]
    [InlineData(null, null, "Say why the agreement changes.")]
    [InlineData(" ", "2026-10-01", "Say why the agreement changes.")]
    [InlineData("Later", "2027-10-01", "A change takes effect today or earlier. Make one that takes effect later on that day.")]
    public async Task AnAmendment_FollowsTheRulesOfTheEditor(string reason, string day, string error)
    {
        // Arrange
        await using var kit = await CreateKitAsync(seesMoney: true);
        var agreement = await kit.CreateAsync(item =>
        {
            item.Name = "Support";
            item.Status = AgreementStatus.Active;
            item.StartDate = new DateOnly(2026, 9, 1);
        });

        // Act
        var result = await kit.Harness.RunAsync(services => services.GetRequiredService<IAgreementAmendmentService>().AmendAsync(
            agreement.ItemId,
            item => item.Name = "Other",
            reason,
            day is null ? null : DateOnly.Parse(day, System.Globalization.CultureInfo.InvariantCulture),
            TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal([error], result.Errors);
    }

    // Today is the agreement's own, not the day it is in UTC.
    [Theory]
    [InlineData("America/New_York", "2026-11-18T02:00:00", "2026-11-17", true)]
    [InlineData("America/New_York", "2026-11-18T02:00:00", "2026-11-18", false)]
    [InlineData("Pacific/Auckland", "2026-11-17T12:00:00", "2026-11-18", true)]
    [InlineData("Pacific/Auckland", "2026-11-17T12:00:00", "2026-11-19", false)]
    public async Task AnAmendment_TakesEffectByTodayOfTheAgreement(string timeZoneId, string now, string day, bool isKept)
    {
        // Arrange
        await using var kit = await CreateKitAsync(seesMoney: true);
        var agreement = await kit.CreateAsync(item =>
        {
            item.Name = "Support";
            item.Status = AgreementStatus.Active;
            item.StartDate = new DateOnly(2026, 9, 1);
            item.TimeZoneId = timeZoneId;
        });
        kit.Now = DateTime.SpecifyKind(DateTime.Parse(now, System.Globalization.CultureInfo.InvariantCulture), DateTimeKind.Utc);

        // Act
        var result = await kit.Harness.RunAsync(services => services.GetRequiredService<IAgreementAmendmentService>().AmendAsync(
            agreement.ItemId,
            item => item.Name = "Other",
            "Agreed",
            DateOnly.Parse(day, System.Globalization.CultureInfo.InvariantCulture),
            TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal(isKept, result.Errors.Count == 0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheChangesOfAnAmendment_LeaveOutMoney_ForSomeoneWhoCantSeeIt(bool seesMoney)
    {
        // Arrange: the hours, their overage rate and a line's price change, and another module's terms.
        await using var kit = await CreateKitAsync(seesMoney);
        var agreement = await kit.CreateAsync(item =>
        {
            item.Name = "Support";
            item.Status = AgreementStatus.Active;
            item.StartDate = new DateOnly(2026, 11, 1);
            item.Additions = [new AgreementAddition { Id = "ws", Description = "Workstations", UnitPrice = 75m }];
            item.Entitlements = [new AgreementEntitlement { Id = "h", Name = "Support hours", Kind = EntitlementKind.Hours, Amount = 600, Period = EntitlementPeriod.Month, OverageRate = 150m }];
        });
        await AgreementPeriodsTests.AmendAsync(kit, agreement.ItemId, item =>
        {
            item.Additions[0].UnitPrice = 81m;
            item.Entitlements[0].Amount = 720;
            item.Entitlements[0].OverageRate = 165m;
            item.Put(new TicketAgreementTerms { ServiceLevelPolicyId = "policy-9" });
        });

        // Act
        var changes = await kit.Harness.RunAsync(
            async services =>
            {
                var query = new DataSourceQuery
                {
                    DataSet = AgreementAmendmentsDataSet.DataSetName,
                    Fields = new HashSet<string>([nameof(AgreementAmendment.Changes)], StringComparer.Ordinal),
                    MaxRows = 100,
                    Context = new DataSourceContext { User = new ClaimsPrincipal() },
                };
                var table = await ReportDesignerTestServices.ReadAsync(new AgreementsReportDataSource([ActivatorUtilities.CreateInstance<AgreementAmendmentsDataSet>(services)]), query, TestContext.Current.CancellationToken);

                return (string)Assert.Single(table.Rows)[table.Fields.ToList().FindIndex(field => field.Name == nameof(AgreementAmendment.Changes))];
            },
            commit: false);

        // Assert
        Assert.Contains("Entitlements: Support hours: Amount: 10 hours → 12 hours", changes, StringComparison.Ordinal);
        Assert.Contains("Other terms changed.", changes, StringComparison.Ordinal);

        foreach (var hidden in new[] { "81", "165", "UnitPrice" })
        {
            Assert.Equal(seesMoney, changes.Contains(hidden, StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task TheRegisterAndTheAmendments_AreNotGroupedInTheDatabase_ForTheirReaderSeesOnlySomeAgreements()
    {
        // Arrange
        await using var kit = await CreateKitAsync(seesMoney: true);

        // Act
        var (register, amendments) = await kit.Harness.RunAsync(
            async services => (
                await ActivatorUtilities.CreateInstance<AgreementRegisterDataSet>(services).AggregateAsync(new DataAggregateQuery(), TestContext.Current.CancellationToken),
                await ActivatorUtilities.CreateInstance<AgreementAmendmentsDataSet>(services).AggregateAsync(new DataAggregateQuery(), TestContext.Current.CancellationToken)),
            commit: false);

        // Assert
        Assert.Null(register);
        Assert.Null(amendments);
    }

    private static AgreementEntitlement PricedHours()
        => new()
        {
            Id = "h",
            Kind = EntitlementKind.Hours,
            Amount = 600,
            Period = EntitlementPeriod.Month,
            OverageRate = 150m,
            TopUp = new EntitlementTopUp { ThresholdPercent = 90, Amount = 120, ValidMonths = 1, Price = 300m },
        };

    private static Task<AgreementsTests.Kit> CreateKitAsync(bool seesMoney)
    {
        var authorization = new Mock<IAuthorizationService>();
        authorization.Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ReturnsAsync((ClaimsPrincipal _, object _, IEnumerable<IAuthorizationRequirement> requirements) =>
                !seesMoney && requirements.OfType<PermissionRequirement>().Any(requirement => requirement.Permission.Name == AgreementsPermissions.ViewAgreementFinancials.Name)
                    ? AuthorizationResult.Failed()
                    : AuthorizationResult.Success());
        var access = new Mock<IAgreementAccessService>();
        access.Setup(service => service.GetScopeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<CancellationToken>())).ReturnsAsync(AccountScope.Everything);

        return AgreementsTests.Kit.CreateAsync(services => services
            .AddSingleton(authorization.Object)
            .AddSingleton(access.Object)
            .AddSingleton(Mock.Of<IHttpContextAccessor>(accessor => accessor.HttpContext == new DefaultHttpContext())));
    }
}
