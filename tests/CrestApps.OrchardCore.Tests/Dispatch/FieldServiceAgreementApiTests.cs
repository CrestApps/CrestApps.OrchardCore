using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Core;
using CrestApps.OrchardCore.Agreements.Core.Indexes;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Dispatch.Api;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.WorkOrders.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Dispatch;

/// <summary>
/// The field service API's reads of service agreements: an agreement's money goes only to who may see it.
/// </summary>
public sealed class FieldServiceAgreementApiTests
{
    private const string AgreementId = "agreement-1";

    [Fact]
    public async Task GetAgreement_WithoutTheFinancialsPermission_LeavesOutTheMoney()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var viewer = CalendarTestHarness.User("viewer", AgreementsPermissions.ViewAgreements.Name);

        // Act
        var result = await harness.RunAsync(services => FieldServiceApiEndpoints.GetAgreementAsync(AgreementId, Context(services, viewer)), commit: false);

        // Assert
        var agreement = Body(result);

        Assert.False(agreement.ContainsKey("additions"));
        Assert.False(Item(agreement, "milestones").ContainsKey("amount"));
        Assert.False(Item(agreement, "entitlements").ContainsKey("overageRate"));
        Assert.False(Item(agreement, "entitlements")["topUp"].AsObject().ContainsKey("price"));
        Assert.False(Item(agreement, "closedPeriods").ContainsKey("overageRate"));
        Assert.False(Item(agreement, "lateAdjustments").ContainsKey("overageRate"));
    }

    [Fact]
    public async Task GetAgreement_WithoutTheFinancialsPermission_KeepsTheRestOfTheAgreement()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var viewer = CalendarTestHarness.User("viewer", AgreementsPermissions.ViewAgreements.Name);

        // Act
        var result = await harness.RunAsync(services => FieldServiceApiEndpoints.GetAgreementAsync(AgreementId, Context(services, viewer)), commit: false);

        // Assert
        var agreement = Body(result);

        Assert.Equal("Gold support", (string)agreement["name"]);
        Assert.Equal("Active", (string)agreement["status"]);
        Assert.Equal("USD", (string)agreement["currency"]);
        Assert.Equal("Kickoff", (string)Item(agreement, "milestones")["name"]);
        // What the agreement gives isn't a price.
        Assert.Equal(5000m, (decimal)Item(agreement, "entitlements")["amount"]);
        Assert.Equal(1000m, (decimal)Item(agreement, "entitlements")["topUp"]["amount"]);
        Assert.Equal(60m, (decimal)Item(agreement, "closedPeriods")["used"]);
        // 'View agreements' is enough to see the price per visit, as on the admin's service agreement page.
        Assert.Equal(120m, (decimal)agreement["properties"][nameof(WorkOrderAgreementTerms)][nameof(WorkOrderAgreementTerms.PricePerVisit)]);
    }

    [Fact]
    public async Task GetAgreement_WithoutTheViewPermission_AnswersForbiddenWithAProblem()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var stranger = CalendarTestHarness.User("stranger");

        // Act
        var result = await harness.RunAsync(services => FieldServiceApiEndpoints.GetAgreementAsync(AgreementId, Context(services, stranger)), commit: false);

        // Assert: a status and a body, not a challenge the site's cookie scheme turns into a redirect.
        var problem = Assert.IsType<ProblemHttpResult>(result);

        Assert.Equal(StatusCodes.Status403Forbidden, problem.StatusCode);
    }

    [Fact]
    public async Task ListAssets_WithoutAPermission_AnswersForbiddenWithAProblem()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var stranger = CalendarTestHarness.User("stranger");

        // Act
        var result = await harness.RunAsync(services => AssetsApiEndpoints.ListAsync(null, null, null, null, null, Context(services, stranger)), commit: false);

        // Assert
        var problem = Assert.IsType<ProblemHttpResult>(result);

        Assert.Equal(StatusCodes.Status403Forbidden, problem.StatusCode);
    }

    [Fact]
    public async Task GetAgreement_WithTheFinancialsPermission_GivesTheWholeAgreement()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var finance = CalendarTestHarness.User("finance", AgreementsPermissions.ViewAgreements.Name, AgreementsPermissions.ViewAgreementFinancials.Name);
        var stored = await harness.RunAsync(async services => await services.GetRequiredService<ICatalog<Agreement>>().FindByIdAsync(AgreementId), commit: false);

        // Act
        var result = await harness.RunAsync(services => FieldServiceApiEndpoints.GetAgreementAsync(AgreementId, Context(services, finance)), commit: false);

        // Assert
        Assert.Equal(JsonSerializer.Serialize(stored, FieldServiceApiEndpoints.JsonOptions), Body(result).ToJsonString(FieldServiceApiEndpoints.JsonOptions));
    }

    [Fact]
    public async Task ListAgreements_WithoutTheFinancialsPermission_GivesNoMoney()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var viewer = CalendarTestHarness.User("viewer", AgreementsPermissions.ViewAgreements.Name);

        // Act
        var result = await harness.RunAsync(services => FieldServiceApiEndpoints.ListAgreementsAsync(null, null, null, null, Context(services, viewer)), commit: false);

        // Assert
        string[] allowed = ["accountId", "customerId", "endDate", "id", "name", "number", "schedules", "startDate", "status"];
        var item = Assert.Single(Body(result)["items"].AsArray()).AsObject();

        Assert.All(item, property => Assert.Contains(property.Key, allowed));
    }

    private static async Task<CalendarTestHarness> CreateAsync()
    {
        var harness = await CalendarTestHarness.CreateAsync(
            services => services.AddAgreementsCore(),
            AgreementsIndexSchema.CreateAsync,
            [new AgreementIndexProvider()],
            [AgreementsConstants.CollectionName]);

        await harness.RunAsync(async services => await services.GetRequiredService<ICatalog<Agreement>>().CreateAsync(NewAgreement()));

        return harness;
    }

    // An agreement with every amount of money an agreement holds.
    private static Agreement NewAgreement()
    {
        var agreement = new Agreement
        {
            ItemId = AgreementId,
            Number = "SA-00001",
            Name = "Gold support",
            Status = AgreementStatus.Active,
            AccountId = "account-1",
            StartDate = new DateOnly(2026, 1, 1),
            Currency = "USD",
            Additions = [new AgreementAddition { Id = "line-1", Description = "Monitoring", Quantity = 2, UnitPrice = 45, UnitCost = 12 }],
            Milestones = [new AgreementMilestone { Id = "milestone-1", Name = "Kickoff", Amount = 750 }],
            Entitlements =
            [
                new AgreementEntitlement
                {
                    Id = "entitlement-1",
                    Kind = EntitlementKind.Money,
                    Amount = 5000,
                    OverageRate = 95,
                    TopUp = new EntitlementTopUp { Amount = 1000, Price = 900 },
                },
            ],
            ClosedPeriods = [new AgreementClosedPeriod { Id = "period-1", EntitlementId = "entitlement-1", Used = 60, OverageRate = 95 }],
            LateAdjustments = [new AgreementLateAdjustment { Id = "late-1", PeriodId = "period-1", Amount = 5, OverageRate = 95 }],
        };

        agreement.Put(new WorkOrderAgreementTerms { Pricing = AgreementPricing.PerVisit, PricePerVisit = 120 });

        return agreement;
    }

    private static DefaultHttpContext Context(IServiceProvider services, ClaimsPrincipal user)
        => new() { User = user, RequestServices = services };

    // The JSON the result writes.
    private static JsonObject Body(IResult result)
        => JsonSerializer.SerializeToNode(((IValueHttpResult)result).Value, FieldServiceApiEndpoints.JsonOptions).AsObject();

    private static JsonObject Item(JsonObject agreement, string name)
        => Assert.Single(agreement[name].AsArray()).AsObject();
}
