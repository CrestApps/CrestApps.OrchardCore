using System.Security.Claims;
using CrestApps.Core;
using CrestApps.OrchardCore.Accounts.Services;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Drivers;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Reports;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Agreements.ViewModels;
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
    [InlineData("Agreed in October", "2026-10-01", null)]
    [InlineData("Agreed in October", "", null)]
    [InlineData("", "2026-10-01", nameof(AgreementLifecycleViewModel.AmendmentReason))]
    [InlineData("Later", "2027-10-01", nameof(AgreementLifecycleViewModel.AmendmentDate))]
    public async Task AChangeMadeInTheEditor_SaysWhyAndFromWhen(string reason, string day, string invalid)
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
            ("AgreementLifecycle.AutoRenew", "true"),
            ("AgreementLifecycle.AmendmentReason", reason),
            ("AgreementLifecycle.AmendmentDate", day));

        // Act
        var amendments = await kit.Harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IAgreementManager>();
            var edited = await manager.FindByIdAsync(agreement.ItemId, TestContext.Current.CancellationToken);
            await ((IDisplayDriver<Agreement>)ActivatorUtilities.CreateInstance<AgreementLifecycleDisplayDriver>(services)).UpdateEditorAsync(edited, context);

            if (context.Updater.ModelState.IsValid)
            {
                await manager.UpdateAsync(edited, cancellationToken: TestContext.Current.CancellationToken);
                await services.GetRequiredService<ISession>().SaveChangesAsync(TestContext.Current.CancellationToken);
            }

            return await services.GetRequiredService<IAgreementAmendmentService>().ListAsync(agreement.ItemId, TestContext.Current.CancellationToken);
        });

        // Assert
        if (invalid is not null)
        {
            Assert.Equal($"AgreementLifecycle.{invalid}", Assert.Single(context.Updater.ModelState, entry => entry.Value.Errors.Count > 0).Key);
            Assert.Empty(amendments);

            return;
        }

        var amendment = Assert.Single(amendments);
        Assert.Equal(reason, amendment.Reason);
        Assert.Equal(day.Length == 0 ? DateOnly.FromDateTime(kit.Now) : new DateOnly(2026, 10, 1), amendment.EffectiveDate);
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
