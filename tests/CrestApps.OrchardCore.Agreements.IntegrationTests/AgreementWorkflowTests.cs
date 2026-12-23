using CrestApps.Core;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.AuditTrail.Indexes;
using OrchardCore.AuditTrail.Models;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.Agreements.IntegrationTests;

/// <summary>
/// The agreement workflows end to end on a real tenant (WP06-T11): W3, a contract from its type to coverage of service
/// work, threshold top-up and renewal. Each of the six industry contract models and Unlimited is configured and resolved.
/// </summary>
[Collection(AgreementsCollection.Name)]
public sealed class AgreementWorkflowTests
{
    private readonly AgreementsTestHost _host;

    public AgreementWorkflowTests(AgreementsTestHost host)
    {
        _host = host;
    }

    [Fact]
    public async Task W3_TypeToCoverageToTopUpAndRenewal()
    {
        // Arrange: a managed-services type with 10 hours a month topped up by 2 hours at 90%, and a catch-all T&M agreement.
        var tenant = await _host.CreateTenantAsync(AgreementsConstants.Features.Agreements, TicketsConstants.Features.Tickets);
        var accountId = "acc-w3";

        var (managed, timeAndMaterials) = await _host.InTenantAsync(tenant, async services =>
        {
            var types = services.GetRequiredService<IAgreementTypeManager>();
            var type = await types.NewAsync(cancellationToken: TestContext.Current.CancellationToken);
            type.Name = "Managed services";
            type.Kind = AgreementKinds.RecurringService;
            type.TermMonths = 12;
            type.Currency = "USD";
            type.Entitlements = [new AgreementEntitlement { Kind = EntitlementKind.Hours, Amount = 600, Period = EntitlementPeriod.Month, TopUp = new EntitlementTopUp { ThresholdPercent = 90, Amount = 120, ValidMonths = 1 } }];
            type.CoverageRules = [new CoverageRule { Include = true, SubjectFilters = [new CoverageSubjectFilter { Kind = "Desk", Values = ["desk-service"] }] }];
            Assert.True((await types.ValidateAsync(type, TestContext.Current.CancellationToken)).Succeeded);
            await types.CreateAsync(type, TestContext.Current.CancellationToken);

            var agreements = services.GetRequiredService<IAgreementManager>();
            var fromType = await services.GetRequiredService<IAgreementTypeService>().NewFromTypeAsync(type.ItemId, TestContext.Current.CancellationToken);
            fromType.AccountId = accountId;
            fromType.TimeZoneId = "UTC";
            fromType.StartDate = DateOnly.FromDateTime(services.GetRequiredService<IClock>().UtcNow).AddDays(-10);
            fromType.EndDate = fromType.StartDate.AddYears(1).AddDays(-1);
            fromType.RenewalPolicy = new AgreementRenewalPolicy { UpliftPercent = 5 };
            fromType.Additions = [new AgreementAddition { Id = "ws", Description = "Workstations", Quantity = 10, UnitPrice = 75m }];
            await agreements.CreateAsync(fromType, TestContext.Current.CancellationToken);

            return (fromType, (Agreement)null);
        });

        timeAndMaterials = await AgreementUsageUnitsTests.CreateAgreementForAsync(_host, tenant, accountId, AgreementKinds.TimeAndMaterials);

        // Act: activate; resolve a service-desk ticket and a project; top up; renew.
        var activated = await _host.InTenantAsync(tenant, services => services.GetRequiredService<IAgreementLifecycleService>().ApplyAsync(managed.ItemId, AgreementAction.Activate, TestContext.Current.CancellationToken));
        var (ticket, project, newTicket) = await _host.InTenantAsync(tenant, async services =>
        {
            var coverage = services.GetRequiredService<IAgreementCoverageService>();
            var today = DateOnly.FromDateTime(services.GetRequiredService<IClock>().UtcNow);
            var onTicket = await coverage.ResolveAsync(new CoverageRequest { AccountId = accountId, WorkDate = today, Subject = new RecordRef("Ticket", "t-1"), SubjectValues = { ["Desk"] = "desk-service" } }, TestContext.Current.CancellationToken);
            var onProject = await coverage.ResolveAsync(new CoverageRequest { AccountId = accountId, WorkDate = today, Subject = new RecordRef("Project", "p-1") }, TestContext.Current.CancellationToken);
            var forNew = await services.GetRequiredService<ITicketAgreementResolver>().FindForNewTicketAsync(accountId, "desk-service", "Ticket", TestContext.Current.CancellationToken);

            return (onTicket, onProject, forNew);
        });
        var topUp = await _host.InTenantAsync(tenant, async services => await services.GetRequiredService<IAgreementTopUpService>().TopUpAsync(managed.ItemId, (await services.GetRequiredService<IAgreementManager>().FindByIdAsync(managed.ItemId, TestContext.Current.CancellationToken)).Entitlements[0].Id, "w3-top-up", cancellationToken: TestContext.Current.CancellationToken));
        var renewed = await _host.InTenantAsync(tenant, services => services.GetRequiredService<IAgreementRenewalService>().RenewAsync(managed.ItemId, cancellationToken: TestContext.Current.CancellationToken));

        // Assert
        Assert.True(activated.Succeeded, string.Join(" ", activated.Errors));
        Assert.Equal((managed.ItemId, "most-specific"), (ticket.AgreementId, ticket.Reason));
        Assert.Equal(managed.Entitlements[0].Id, ticket.EntitlementId);
        Assert.Equal(timeAndMaterials.ItemId, project.AgreementId);
        Assert.Equal(managed.ItemId, newTicket?.AgreementId);
        Assert.True(topUp.Succeeded, string.Join(" ", topUp.Errors));
        Assert.Single(topUp.Agreement.Entitlements[0].Purchases);
        Assert.True(renewed.Succeeded, string.Join(" ", renewed.Errors));
        Assert.Equal((2, AgreementStatus.Active, 78.75m), (renewed.Created.VersionNumber, renewed.Created.Status, renewed.Created.Additions[0].UnitPrice));
        // Renewed before its end, it stays in force until then; the renewal starts the day after.
        Assert.Equal((AgreementStatus.Active, renewed.Created.ItemId), (renewed.Agreement.Status, renewed.Agreement.RenewedById));
        Assert.Equal(managed.EndDate.Value.AddDays(1), renewed.Created.StartDate);
    }

    [Fact]
    public async Task OnASite_TheObserversAreToldOfAStatusChange()
    {
        // Arrange: the audit trail is one of the observers.
        var tenant = await _host.CreateTenantAsync(AgreementsConstants.Features.Agreements, "OrchardCore.AuditTrail");
        var agreement = await AgreementUsageUnitsTests.CreateAgreementAsync(_host, tenant, AgreementKinds.TimeAndMaterials);

        // Act
        var suspended = await _host.InTenantAsync(tenant, services => services.GetRequiredService<IAgreementLifecycleService>().ApplyAsync(agreement.ItemId, AgreementAction.Suspend, TestContext.Current.CancellationToken));
        var told = await _host.InTenantAsync(tenant, async services => (await services.GetRequiredService<global::YesSql.ISession>()
            .Query<AuditTrailEvent, AuditTrailEventIndex>(index => index.Category == "Agreements" && index.CorrelationId == agreement.ItemId, collection: AuditTrailEvent.Collection)
            .ListAsync(TestContext.Current.CancellationToken)).Select(item => item.Name).ToList());

        // Assert
        Assert.True(suspended.Succeeded, string.Join(" ", suspended.Errors));
        Assert.Single(told, "AgreementStatusChanged");
    }

    [Fact]
    public async Task ContractModels_AllConfigured_AndResolved()
    {
        // Arrange: one agreement of each of the six industry contract models, and an Unlimited one, each for its own account.
        var tenant = await _host.CreateTenantAsync(AgreementsConstants.Features.Agreements);
        await AgreementEditorTests.BillAsync(_host, tenant);
        var models = new (string Kind, AgreementEntitlement Entitlement)[]
        {
            (AgreementKinds.RecurringService, new AgreementEntitlement { Id = "e", Kind = EntitlementKind.Hours, Amount = 600, Period = EntitlementPeriod.Month }),
            (AgreementKinds.BlockHours, new AgreementEntitlement { Id = "e", Kind = EntitlementKind.Hours, Amount = 1200, Period = EntitlementPeriod.Term }),
            (AgreementKinds.Retainer, new AgreementEntitlement { Id = "e", Kind = EntitlementKind.Money, Amount = 5000, Period = EntitlementPeriod.Month }),
            (AgreementKinds.PerIncident, new AgreementEntitlement { Id = "e", Kind = EntitlementKind.Incidents, Amount = 10, Period = EntitlementPeriod.Month }),
            (AgreementKinds.TimeAndMaterials, null),
            (AgreementKinds.FixedPrice, null),
            (AgreementKinds.Umbrella, new AgreementEntitlement { Id = "e", Kind = EntitlementKind.Unlimited, Period = EntitlementPeriod.Term }),
        };
        var created = new List<Agreement>();

        foreach (var (kind, entitlement) in models)
        {
            created.Add(await AgreementUsageUnitsTests.CreateAgreementAsync(_host, tenant, kind, entitlement is null ? [] : [entitlement]));
        }

        // Act
        var decisions = await _host.InTenantAsync(tenant, async services =>
        {
            var coverage = services.GetRequiredService<IAgreementCoverageService>();
            var today = DateOnly.FromDateTime(services.GetRequiredService<IClock>().UtcNow);
            var result = new List<CoverageDecision>();

            foreach (var agreement in created)
            {
                result.Add(await coverage.ResolveAsync(new CoverageRequest { AccountId = agreement.AccountId, WorkDate = today, Subject = new RecordRef("Ticket", "t-1") }, TestContext.Current.CancellationToken));
            }

            return result;
        });

        // Assert
        Assert.Equal(created.Select(agreement => agreement.ItemId), decisions.Select(decision => decision.AgreementId));
        Assert.Equal(["e", "e", "e", "e", null, null, "e"], decisions.Select(decision => decision.EntitlementId));
    }
}
