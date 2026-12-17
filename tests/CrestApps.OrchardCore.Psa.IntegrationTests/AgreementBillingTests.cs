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

    [Theory]
    [InlineData(AdditionTiming.Advance, AdditionProRata.None, 0, 310)]
    [InlineData(AdditionTiming.Advance, AdditionProRata.Daily, 140, 170)]
    [InlineData(AdditionTiming.Arrears, AdditionProRata.None, 0, 310)]
    [InlineData(AdditionTiming.Arrears, AdditionProRata.Daily, 140, 170)]
    public async Task MidMonthRenewal_TheMonthIsBilledOnce(AdditionTiming timing, AdditionProRata proRata, int oldAgreementBills, int renewalBills)
    {
        // Arrange: next year, an agreement from 1 January to 14 May with a line of 310.00 a month, renewed before its end;
        // the renewal starts on 15 May. May has 31 days: 14 are the old agreement's, 17 the renewal's.
        var tenant = await _host.CreateTenantAsync(AgreementsConstants.Features.Billing);
        var agreement = await CreateUpToMidMayAsync(tenant, timing, proRata);
        await ActivateAsync(tenant, agreement.ItemId);
        await LeaveInvoicesDraftAsync(tenant, agreement.ItemId);
        var renewal = await RenewAsync(tenant, agreement.ItemId);
        await LeaveInvoicesDraftAsync(tenant, renewal.ItemId);

        // Act: both agreements are billed on each day either could bill May.
        var may = new DateOnly(agreement.StartDate.Year, 5, 1);
        var invoices = await RunOnAsync(tenant, [agreement.ItemId, renewal.ItemId], may.AddDays(-1), may, may.AddDays(13), may.AddDays(14), may.AddDays(30));

        // Assert: pro-rata, each bills its days; otherwise the renewal, in force for the rest of the month, bills it whole
        // and the old agreement nothing. Never both.
        Assert.Equal(oldAgreementBills, BilledFor(invoices, agreement.ItemId, may));
        Assert.Equal(renewalBills, BilledFor(invoices, renewal.ItemId, may));
    }

    [Theory]
    [InlineData(AdditionProRata.None, 310)]
    [InlineData(AdditionProRata.Daily, 140)]
    public async Task EndsMidMonth_ArrearsLineBillsItsLastPartMonthWhenItEnds(AdditionProRata proRata, int lastMonth)
    {
        // Arrange: next year, an agreement from 1 January to 14 May with a line of 310.00 a month billed at the end of
        // each month, not renewed.
        var tenant = await _host.CreateTenantAsync(AgreementsConstants.Features.Billing);
        var agreement = await CreateUpToMidMayAsync(tenant, AdditionTiming.Arrears, proRata);
        await ActivateAsync(tenant, agreement.ItemId);
        await LeaveInvoicesDraftAsync(tenant, agreement.ItemId);
        var end = agreement.EndDate.Value;

        // Act: billed on the last day of April, on its end and on the last day of May.
        var invoices = await RunOnAsync(tenant, [agreement.ItemId], end.AddDays(-14), end, end.AddDays(17));

        // Assert: April whole, and May on the agreement's last day: by its 14 days pro-rata, whole otherwise.
        Assert.Equal(310, BilledFor(invoices, agreement.ItemId, end.AddMonths(-1)));
        var last = Assert.Single(invoices, invoice => invoice.ServiceStart?.Month == 5);
        Assert.Equal(end, last.ServiceStart);
        Assert.Equal(lastMonth, BilledFor(invoices, agreement.ItemId, end));
    }

    [Fact]
    public async Task RenewedAfterTheOldAgreementBilledTheMonth_TheRenewalBillsFromTheNextMonth()
    {
        // Arrange: the old agreement billed May in advance, whole, before it was renewed.
        var tenant = await _host.CreateTenantAsync(AgreementsConstants.Features.Billing);
        var agreement = await CreateUpToMidMayAsync(tenant, AdditionTiming.Advance, AdditionProRata.None);
        await ActivateAsync(tenant, agreement.ItemId);
        await LeaveInvoicesDraftAsync(tenant, agreement.ItemId);
        var may = new DateOnly(agreement.StartDate.Year, 5, 1);
        var before = await RunOnAsync(tenant, [agreement.ItemId], may);

        // Act
        var renewal = await RenewAsync(tenant, agreement.ItemId);
        await LeaveInvoicesDraftAsync(tenant, renewal.ItemId);
        var after = await RunOnAsync(tenant, [agreement.ItemId, renewal.ItemId], may, may.AddDays(14), may.AddMonths(1));

        // Assert: May is the old agreement's, billed once; the renewal starts with June.
        Assert.Equal(310, BilledFor(before, agreement.ItemId, may));
        Assert.Equal(0, BilledFor(after, agreement.ItemId, may));
        Assert.Equal(0, BilledFor(after, renewal.ItemId, may));
        Assert.Equal(310, BilledFor(after, renewal.ItemId, may.AddMonths(1)));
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

    // A draft from 1 January to 14 May next year with one line of 310.00 a month.
    private Task<Agreement> CreateUpToMidMayAsync(PsaTenant tenant, AdditionTiming timing, AdditionProRata proRata)
        => CreateDraftAsync(tenant, agreement =>
        {
            var year = agreement.StartDate.Year + 1;
            agreement.StartDate = new DateOnly(year, 1, 1);
            agreement.EndDate = new DateOnly(year, 5, 14);
            agreement.Additions = [new AgreementAddition { Id = "fw", Description = "Firewall", Quantity = 1, UnitPrice = 310m, Timing = timing, ProRata = proRata }];
        });

    private async Task<Agreement> RenewAsync(PsaTenant tenant, string agreementId)
    {
        var renewed = await _host.InTenantAsync(tenant, services => services.GetRequiredService<IAgreementRenewalService>().RenewAsync(agreementId, 0, TestContext.Current.CancellationToken));

        Assert.True(renewed.Succeeded, string.Join(" ", renewed.Errors));

        return renewed.Created;
    }

    // Runs the agreements' billing on each day, in order, and gives the invoices made.
    private async Task<List<Invoice>> RunOnAsync(PsaTenant tenant, string[] agreementIds, params DateOnly[] days)
    {
        var invoices = new List<Invoice>();

        foreach (var day in days)
        {
            foreach (var agreementId in agreementIds)
            {
                var run = await _host.InTenantAsync(tenant, services => services.GetRequiredService<AgreementBillingService>().RunAsync(agreementId, day, TestContext.Current.CancellationToken));

                Assert.True(run?.Succeeded != false, string.Join(" ", run?.Errors ?? []));
                invoices.AddRange(run?.Invoices ?? []);
            }
        }

        return invoices;
    }

    // What the invoices bill for an agreement's lines for the calendar month of a day.
    private static decimal BilledFor(List<Invoice> invoices, string agreementId, DateOnly month)
        => invoices
            .Where(invoice => invoice.ServiceStart is { } start && start.Year == month.Year && start.Month == month.Month)
            .SelectMany(invoice => invoice.Lines)
            .Where(line => line.SourceId?.StartsWith(agreementId + ":", StringComparison.Ordinal) == true)
            .Sum(line => line.Quantity * line.UnitPrice);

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
