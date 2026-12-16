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
    [Fact]
    public async Task MonthlyAndYearlyLines_YearlyLineInvoicedOnceAYear()
    {
        // Arrange: next calendar year, 10 workstations at 75.00 a month and a backup at 1,200.00 a year.
        var tenant = await _host.CreateTenantAsync(AgreementsConstants.Features.Billing);
        var agreement = await CreateDraftForYearAsync(tenant,
            new AgreementAddition { Id = "ws", Description = "Workstations", Quantity = 10, UnitPrice = 75m },
            new AgreementAddition { Id = "bk", Description = "Backup", Quantity = 1, UnitPrice = 1200m, Frequency = AdditionFrequency.Year });

        // Act: activate, then run on the first of each month of the year, as the hourly task does.
        await ActivateAsync(tenant, agreement.ItemId);
        await LeaveInvoicesDraftAsync(tenant, agreement.ItemId);
        var invoices = await RunEachMonthAsync(tenant, agreement);

        // Assert: the yearly line on one invoice, the monthly one on twelve.
        var lines = invoices.SelectMany(invoice => invoice.Lines).ToList();
        Assert.Equal(1200m, Assert.Single(lines, line => line.Name == "Backup").UnitPrice);
        Assert.Equal(12, lines.Count(line => line.Name == "Workstations"));
        Assert.Equal(12 * 750m + 1200m, lines.Sum(line => line.Quantity * line.UnitPrice));

        // Each invoice line still names the agreement line it came from, as prepaid revenue reads it.
        Assert.All(lines, line => Assert.Equal(AgreementBillingService.SourceType, line.SourceType));
        Assert.Contains(lines, line => line.SourceId == agreement.ItemId + ":bk");
    }

    [Fact]
    public async Task MonthlyAndQuarterlyLines_QuarterlyLineInvoicedOnceAQuarter()
    {
        // Arrange
        var tenant = await _host.CreateTenantAsync(AgreementsConstants.Features.Billing);
        var agreement = await CreateDraftForYearAsync(tenant,
            new AgreementAddition { Id = "ws", Description = "Workstations", Quantity = 10, UnitPrice = 75m },
            new AgreementAddition { Id = "rv", Description = "Quarterly review", Quantity = 1, UnitPrice = 300m, Frequency = AdditionFrequency.Quarter });

        // Act
        await ActivateAsync(tenant, agreement.ItemId);
        await LeaveInvoicesDraftAsync(tenant, agreement.ItemId);
        var invoices = await RunEachMonthAsync(tenant, agreement);

        // Assert: January, April, July and October.
        var reviews = invoices.Where(invoice => invoice.Lines.Any(line => line.Name == "Quarterly review")).Select(invoice => invoice.ServiceStart).ToList();
        Assert.Equal([1, 4, 7, 10], reviews.Select(day => day.Value.Month));
        Assert.Equal(12, invoices.SelectMany(invoice => invoice.Lines).Count(line => line.Name == "Workstations"));
    }

    [Fact]
    public async Task SingleYearlyLine_OneInvoiceAYear()
    {
        // Arrange
        var tenant = await _host.CreateTenantAsync(AgreementsConstants.Features.Billing);
        var agreement = await CreateDraftForYearAsync(tenant,
            new AgreementAddition { Id = "bk", Description = "Backup", Quantity = 1, UnitPrice = 1200m, Frequency = AdditionFrequency.Year });

        // Act
        await ActivateAsync(tenant, agreement.ItemId);
        await LeaveInvoicesDraftAsync(tenant, agreement.ItemId);
        var invoices = await RunEachMonthAsync(tenant, agreement);

        // Assert
        var invoice = Assert.Single(invoices);
        Assert.Equal((agreement.StartDate, 1200m), (invoice.ServiceStart.Value, invoice.Lines.Sum(line => line.Quantity * line.UnitPrice)));
    }

    [Fact]
    public async Task SuspendThenResume_BillingCarriesOn()
    {
        // Arrange
        var tenant = await _host.CreateTenantAsync(AgreementsConstants.Features.Billing);
        var agreement = await CreateDraftAsync(tenant);
        await ActivateAsync(tenant, agreement.ItemId);

        // Act
        var suspended = await ApplyAsync(tenant, agreement.ItemId, AgreementAction.Suspend);
        var whileSuspended = Assert.Single(await PlansOfAsync(tenant, agreement.ItemId));
        var resumed = await ApplyAsync(tenant, agreement.ItemId, AgreementAction.Resume);
        await LeaveInvoicesDraftAsync(tenant, agreement.ItemId);
        var plan = Assert.Single(await PlansOfAsync(tenant, agreement.ItemId));
        var run = await _host.InTenantAsync(tenant, services => services.GetRequiredService<AgreementBillingService>().RunAsync(agreement.ItemId, plan.NextRunDate.Value, TestContext.Current.CancellationToken));

        // Assert: paused while suspended, active again after, and it invoices.
        Assert.True(suspended.Succeeded && resumed.Succeeded);
        Assert.Equal(RecurringPlanStatus.Paused, whileSuspended.Status);
        Assert.Equal(whileSuspended.ItemId, plan.ItemId);
        Assert.Equal(RecurringPlanStatus.Active, plan.Status);
        Assert.Single(run.Invoices);
    }

    [Fact]
    public async Task Renewal_GetsAPlanOfItsOwn()
    {
        // Arrange: an agreement for this year, renewed before its end.
        var tenant = await _host.CreateTenantAsync(AgreementsConstants.Features.Billing);
        var agreement = await CreateDraftAsync(tenant, item => item.EndDate = item.StartDate.AddYears(1).AddDays(-1));
        await ActivateAsync(tenant, agreement.ItemId);
        var original = Assert.Single(await PlansOfAsync(tenant, agreement.ItemId));

        // Act
        var renewed = await _host.InTenantAsync(tenant, services => services.GetRequiredService<IAgreementRenewalService>().RenewAsync(agreement.ItemId, cancellationToken: TestContext.Current.CancellationToken));
        var renewalPlan = Assert.Single(await PlansOfAsync(tenant, renewed.Created.ItemId));
        var originalAfter = Assert.Single(await PlansOfAsync(tenant, agreement.ItemId));

        // Assert: the renewal bills on its own plan from its first day; the original's plan is untouched.
        Assert.True(renewed.Succeeded, string.Join(" ", renewed.Errors));
        Assert.NotEqual(original.ItemId, renewalPlan.ItemId);
        Assert.Equal((AgreementBillingService.SourceType, renewed.Created.ItemId), (renewalPlan.SourceType, renewalPlan.SourceId));
        Assert.Equal((RecurringPlanStatus.Active, renewed.Created.StartDate), (renewalPlan.Status, renewalPlan.NextRunDate.Value));
        Assert.Equal((RecurringPlanStatus.Active, agreement.ItemId, original.NextRunDate), (originalAfter.Status, originalAfter.SourceId, originalAfter.NextRunDate));
    }

    [Fact]
    public async Task ACopyCarryingAnotherAgreementsPlan_NeverBillsThroughIt()
    {
        // Arrange: an active agreement, and a copy for another account that still carries its billing state.
        var tenant = await _host.CreateTenantAsync(AgreementsConstants.Features.Billing);
        var agreement = await CreateDraftAsync(tenant);
        await ActivateAsync(tenant, agreement.ItemId);
        var original = Assert.Single(await PlansOfAsync(tenant, agreement.ItemId));
        var copy = await CreateDraftAsync(tenant, item =>
        {
            item.AccountId = "acc-other";
            item.Put(new AgreementBillingState { RecurringPlans = { [AgreementBillingService.PlanKeyOf(new AgreementAddition())] = original.ItemId }, PlanIds = [original.ItemId] });
        });

        // Act
        await ActivateAsync(tenant, copy.ItemId);
        var copyPlan = Assert.Single(await PlansOfAsync(tenant, copy.ItemId));
        var originalAfter = await _host.InTenantAsync(tenant, services => services.GetRequiredService<IRecurringPlanManager>().FindByIdAsync(original.ItemId, TestContext.Current.CancellationToken).AsTask());

        // Assert: the copy has a plan of its own; the original's still bills the original's account.
        Assert.NotEqual(original.ItemId, copyPlan.ItemId);
        Assert.Equal("acc-other", copyPlan.BillTo.Party.Id);
        Assert.Equal(agreement.AccountId, originalAfter.BillTo.Party.Id);
        Assert.Equal(RecurringPlanStatus.Active, originalAfter.Status);
    }

    [Fact]
    public async Task SavedAsCancelled_ThePlanStops()
    {
        // Arrange: an active agreement whose status is saved as Cancelled, as an editor save does.
        var tenant = await _host.CreateTenantAsync(AgreementsConstants.Features.Billing);
        var agreement = await CreateDraftAsync(tenant);
        await ActivateAsync(tenant, agreement.ItemId);

        // Act
        await _host.InTenantAsync(tenant, async services =>
        {
            var manager = services.GetRequiredService<IAgreementManager>();
            var stored = await manager.FindByIdAsync(agreement.ItemId, TestContext.Current.CancellationToken);
            stored.Status = AgreementStatus.Canceled;
            await manager.UpdateAsync(stored, null, TestContext.Current.CancellationToken);
        });
        var plan = Assert.Single(await PlansOfAsync(tenant, agreement.ItemId));

        // Assert
        Assert.Equal(RecurringPlanStatus.Canceled, plan.Status);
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

    // The managed services draft, changed before it is stored.
    private Task<Agreement> CreateDraftAsync(PsaTenant tenant, Action<Agreement> configure)
        => _host.InTenantAsync(tenant, async services =>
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
            agreement.Additions = [new AgreementAddition { Id = "ws", Description = "Workstations", Quantity = 10, UnitPrice = 75m }];
            configure(agreement);
            await manager.CreateAsync(agreement, TestContext.Current.CancellationToken);

            return agreement;
        });

    // A draft for the whole of next calendar year with the given lines.
    private Task<Agreement> CreateDraftForYearAsync(PsaTenant tenant, params AgreementAddition[] additions)
        => CreateDraftAsync(tenant, agreement =>
        {
            var year = agreement.StartDate.Year + 1;
            agreement.StartDate = new DateOnly(year, 1, 1);
            agreement.EndDate = new DateOnly(year, 12, 31);
            agreement.Additions = [.. additions];
        });

    private async Task ActivateAsync(PsaTenant tenant, string agreementId)
    {
        var activated = await ApplyAsync(tenant, agreementId, AgreementAction.Activate);

        Assert.True(activated.Succeeded, string.Join(" ", activated.Errors));
    }

    private Task<AgreementCommandResult> ApplyAsync(PsaTenant tenant, string agreementId, AgreementAction action)
        => _host.InTenantAsync(tenant, services => services.GetRequiredService<IAgreementLifecycleService>().ApplyAsync(agreementId, action, TestContext.Current.CancellationToken));

    // Leaves the invoices of the agreement's plans drafts: an invoice can't be issued before its date, and these runs
    // are on days to come.
    private Task LeaveInvoicesDraftAsync(PsaTenant tenant, string agreementId)
        => _host.InTenantAsync(tenant, async services =>
        {
            var plans = services.GetRequiredService<IRecurringPlanManager>();
            var agreement = await services.GetRequiredService<IAgreementManager>().FindByIdAsync(agreementId, TestContext.Current.CancellationToken);

            Assert.True(agreement.TryGet<AgreementBillingState>(out var state));

            foreach (var planId in state.RecurringPlans.Values)
            {
                var plan = await plans.FindByIdAsync(planId, TestContext.Current.CancellationToken);
                plan.Mode = RecurringPlanMode.Draft;
                await plans.UpdateAsync(plan, null, TestContext.Current.CancellationToken);
            }
        });

    // Runs the agreement's billing on the first and the last day of each month of its year, as the hourly task does.
    private async Task<List<Invoice>> RunEachMonthAsync(PsaTenant tenant, Agreement agreement)
    {
        var invoices = new List<Invoice>();

        for (var month = agreement.StartDate; month <= agreement.EndDate; month = month.AddMonths(1))
        {
            foreach (var day in new[] { month, month.AddMonths(1).AddDays(-1) })
            {
                var run = await _host.InTenantAsync(tenant, services => services.GetRequiredService<AgreementBillingService>().RunAsync(agreement.ItemId, day, TestContext.Current.CancellationToken));

                Assert.True(run?.Succeeded != false, string.Join(" ", run?.Errors ?? []));
                invoices.AddRange(run?.Invoices ?? []);
            }
        }

        return invoices;
    }

    // The agreement's plan, through the id the bridge keeps on it: one plan per agreement.
    private Task<List<RecurringPlan>> PlansOfAsync(PsaTenant tenant, string agreementId)
        => _host.InTenantAsync(tenant, async services =>
        {
            var agreement = await services.GetRequiredService<IAgreementManager>().FindByIdAsync(agreementId, TestContext.Current.CancellationToken);

            var plans = new List<RecurringPlan>();

            if (agreement.TryGet<AgreementBillingState>(out var state))
            {
                foreach (var planId in state.RecurringPlans.Values)
                {
                    plans.Add(await services.GetRequiredService<IRecurringPlanManager>().FindByIdAsync(planId, TestContext.Current.CancellationToken));
                }
            }

            return plans;
        });
}
