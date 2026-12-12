using CrestApps.Core;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Billing;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Psa.IntegrationTests;

/// <summary>
/// The Agreements Billing bridge on a real tenant (WP06-T09; workflow W8): activating an agreement with recurring lines
/// makes one recurring plan, running a day twice invoices once, and overage becomes one billable item however often it is
/// posted.
/// </summary>
[Collection(PsaCollection.Name)]
public sealed class AgreementBillingTests
{
    private readonly PsaTestHost _host;

    public AgreementBillingTests(PsaTestHost host)
    {
        _host = host;
    }

    [Fact]
    public async Task Activate_OneRecurringPlan()
    {
        // Arrange
        var tenant = await _host.CreateTenantAsync(AgreementsConstants.Features.Billing);
        var agreement = await CreateDraftAsync(tenant);

        // Act: activate, then save it twice more.
        await _host.InTenantAsync(tenant, services => services.GetRequiredService<IAgreementLifecycleService>().ApplyAsync(agreement.ItemId, AgreementAction.Activate, TestContext.Current.CancellationToken));
        await _host.InTenantAsync(tenant, async services => await services.GetRequiredService<AgreementBillingService>().SyncAsync(await services.GetRequiredService<IAgreementManager>().FindByIdAsync(agreement.ItemId, TestContext.Current.CancellationToken), TestContext.Current.CancellationToken));
        await _host.InTenantAsync(tenant, async services => await services.GetRequiredService<AgreementBillingService>().SyncAsync(await services.GetRequiredService<IAgreementManager>().FindByIdAsync(agreement.ItemId, TestContext.Current.CancellationToken), TestContext.Current.CancellationToken));
        var plans = await PlansOfAsync(tenant, agreement.ItemId);

        // Assert
        var plan = Assert.Single(plans);
        Assert.Equal(RecurringPlanStatus.Active, plan.Status);
        Assert.Equal(2, plan.Lines.Count);
    }

    [Fact]
    public async Task RunTwice_InvoicesOnce()
    {
        // Arrange
        var tenant = await _host.CreateTenantAsync(AgreementsConstants.Features.Billing);
        var agreement = await CreateDraftAsync(tenant);
        await _host.InTenantAsync(tenant, services => services.GetRequiredService<IAgreementLifecycleService>().ApplyAsync(agreement.ItemId, AgreementAction.Activate, TestContext.Current.CancellationToken));
        var plan = Assert.Single(await PlansOfAsync(tenant, agreement.ItemId));
        var runDate = plan.NextRunDate ?? plan.StartDate;

        // Act
        var first = await _host.InTenantAsync(tenant, services => services.GetRequiredService<AgreementBillingService>().RunAsync(agreement.ItemId, runDate, TestContext.Current.CancellationToken));
        var second = await _host.InTenantAsync(tenant, services => services.GetRequiredService<AgreementBillingService>().RunAsync(agreement.ItemId, runDate, TestContext.Current.CancellationToken));
        var after = Assert.Single(await PlansOfAsync(tenant, agreement.ItemId));

        // Assert
        Assert.True(first.Succeeded, string.Join(" ", first.Errors));
        var invoice = Assert.Single(first.Invoices);
        Assert.Empty(second.Invoices);
        Assert.Single(after.Runs, run => !string.IsNullOrEmpty(run.InvoiceId));
        Assert.Equal(10m, invoice.Lines.Single(line => line.Name == "Workstations").Quantity);
    }

    [Fact]
    public async Task Milestone_ItemOnce()
    {
        // Arrange: a fixed-price agreement with a milestone of 5,000.00 due yesterday.
        var tenant = await _host.CreateTenantAsync(AgreementsConstants.Features.Billing);
        var agreement = await _host.InTenantAsync(tenant, async services =>
        {
            var manager = services.GetRequiredService<IAgreementManager>();
            var today = DateOnly.FromDateTime(services.GetRequiredService<IClock>().UtcNow);
            var created = await manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);
            created.Name = "Fixed price";
            created.AccountId = "acc-fixed";
            created.Kind = AgreementKinds.FixedPrice;
            created.Currency = "USD";
            created.TimeZoneId = "UTC";
            created.Status = AgreementStatus.Active;
            created.StartDate = today.AddDays(-20);
            created.Milestones = [new AgreementMilestone { Id = "m1", Name = "Design", Amount = 5000m, DueDate = today.AddDays(-1) }];
            await manager.CreateAsync(created, TestContext.Current.CancellationToken);

            return created;
        });

        // Act
        var first = await _host.InTenantAsync(tenant, services => services.GetRequiredService<AgreementBillingService>().PostBillableAsync(agreement.ItemId, TestContext.Current.CancellationToken));
        var second = await _host.InTenantAsync(tenant, services => services.GetRequiredService<AgreementBillingService>().PostBillableAsync(agreement.ItemId, TestContext.Current.CancellationToken));
        var (item, milestone) = await _host.InTenantAsync(tenant, async services =>
        {
            var stored = await services.GetRequiredService<IAgreementManager>().FindByIdAsync(agreement.ItemId, TestContext.Current.CancellationToken);

            return (await services.GetRequiredService<IBillableItemManager>().FindByIdAsync(stored.Milestones[0].BillableItemId, TestContext.Current.CancellationToken), stored.Milestones[0]);
        });

        // Assert
        Assert.Equal((1, 0), (first, second));
        Assert.Equal(MilestoneStatus.Billable, milestone.Status);
        Assert.Equal((5000m, "USD", AgreementBillingService.SourceType, agreement.ItemId), (item.UnitPrice, item.Currency, item.SourceType, item.SourceId));
    }
    internal static Task<Agreement> CreateDraftAsync(PsaTestHost host, PsaTenant tenant)
        => host.InTenantAsync(tenant, async services =>
        {
            var manager = services.GetRequiredService<IAgreementManager>();
            var today = DateOnly.FromDateTime(services.GetRequiredService<IClock>().UtcNow);
            var agreement = await manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);
            agreement.Name = "Managed services";
            agreement.AccountId = "acc-msp";
            agreement.Kind = AgreementKinds.RecurringService;
            agreement.Currency = "USD";
            agreement.TimeZoneId = "UTC";
            agreement.StartDate = new DateOnly(today.Year, today.Month, 1);
            agreement.Additions =
            [
                new AgreementAddition { Id = "ws", Description = "Workstations", Quantity = 10, UnitPrice = 75m },
                new AgreementAddition { Id = "srv", Description = "Servers", Quantity = 2, UnitPrice = 225m },
            ];
            await manager.CreateAsync(agreement, TestContext.Current.CancellationToken);

            return agreement;
        });

    private Task<Agreement> CreateDraftAsync(PsaTenant tenant)
        => CreateDraftAsync(_host, tenant);

    // The agreement's plan, through the id the bridge keeps on it: one plan per agreement.
    private Task<List<RecurringPlan>> PlansOfAsync(PsaTenant tenant, string agreementId)
        => _host.InTenantAsync(tenant, async services =>
        {
            var agreement = await services.GetRequiredService<IAgreementManager>().FindByIdAsync(agreementId, TestContext.Current.CancellationToken);

            return agreement.TryGet<AgreementBillingState>(out var state) && await services.GetRequiredService<IRecurringPlanManager>().FindByIdAsync(state.RecurringPlanId, TestContext.Current.CancellationToken) is { } plan
                ? [plan]
                : new List<RecurringPlan>();
        });
}
