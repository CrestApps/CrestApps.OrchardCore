using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Invoicing;

/// <summary>
/// A plan another feature keeps: its source writes the lines of each run, saves its own bookkeeping with the invoice, and
/// while the source is off the plan waits instead of billing what its lines happen to say.
/// </summary>
public sealed class RecurringPlanSourceTests
{
    private static readonly DateOnly _today = DateOnly.FromDateTime(InvoicingTestHarness.Now);

    [Fact]
    public async Task TheSource_WritesTheLines_InsteadOfThePlansOwn()
    {
        // Arrange
        var source = new Source(context => context.Invoice.Lines.Add(new DocumentLine { Id = "own", Name = "As agreed", Quantity = 1, UnitPrice = 42m }));
        await using var harness = await InvoicingTestHarness.CreateAsync(configureServices: services => services.AddSingleton<IRecurringPlanSource>(source));
        var plan = await CreateActiveAsync(harness);

        // Act
        var result = await RunAsync(harness, plan.ItemId);

        // Assert
        var invoice = await harness.FindInvoiceAsync(Assert.Single(result.Invoices).ItemId);
        Assert.Equal((42m, 1), (invoice.Totals.Total, source.Written));
        Assert.Equal("As agreed", Assert.Single(invoice.Lines).Name);
    }

    [Fact]
    public async Task NothingToBill_MakesNoInvoice_AndThePlanMovesOn()
    {
        // Arrange
        var source = new Source(_ => { });
        await using var harness = await InvoicingTestHarness.CreateAsync(configureServices: services => services.AddSingleton<IRecurringPlanSource>(source));
        var plan = await CreateActiveAsync(harness);

        // Act
        var result = await RunAsync(harness, plan.ItemId);

        // Assert
        var stored = await FindAsync(harness, plan.ItemId);
        Assert.Empty(result.Invoices);
        Assert.Equal((RecurringRunOutcome.Skipped, new DateOnly(2026, 12, 1), 0), (Assert.Single(stored.Runs).Outcome, stored.NextRunDate, source.Written));
    }

    [Fact]
    public async Task WhileItsSourceIsOff_ThePlanWaits()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var plan = await CreateActiveAsync(harness);

        // Act
        var result = await RunAsync(harness, plan.ItemId);
        var made = await harness.InScopeAsync(services => services.GetRequiredService<IRecurringPlanService>().RunDueAsync(_today, TestContext.Current.CancellationToken));

        // Assert
        var stored = await FindAsync(harness, plan.ItemId);
        Assert.False(result.Succeeded);
        Assert.Equal(0, made);
        Assert.Equal((new DateOnly(2026, 11, 1), RecurringPlanStatus.Active), (stored.NextRunDate, stored.Status));
        Assert.Empty(stored.Runs);
    }

    private static Task<RecurringPlanResult> RunAsync(InvoicingTestHarness harness, string id)
        => harness.InScopeAsync(services => services.GetRequiredService<IRecurringPlanService>().RunAsync(id, _today, TestContext.Current.CancellationToken));

    private static Task<RecurringPlan> FindAsync(InvoicingTestHarness harness, string id)
        => harness.InScopeAsync(services => services.GetRequiredService<IRecurringPlanManager>().FindByIdAsync(id, TestContext.Current.CancellationToken).AsTask());

    private static async Task<RecurringPlan> CreateActiveAsync(InvoicingTestHarness harness)
    {
        var plan = await harness.InScopeAsync(async services =>
        {
            var manager = services.GetRequiredService<IRecurringPlanManager>();
            var created = await manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

            created.Name = "Agreement";
            created.Source = "Test";
            created.Rule = "FREQ=MONTHLY;BYMONTHDAY=1";
            created.StartDate = new DateOnly(2026, 11, 1);
            created.Mode = RecurringPlanMode.Issue;
            created.Currency = "USD";
            created.BillTo = new DocumentParty { Contact = new ContactInfo { Name = "Fabrikam Ltd.", Email = "ap@fabrikam.example" } };
            created.Lines.Add(new DocumentLine { Id = "line-1", Name = "Expected", Quantity = 1m, UnitPrice = 100m });
            await manager.CreateAsync(created, TestContext.Current.CancellationToken);

            return created;
        });

        var activated = await harness.InScopeAsync(services => services.GetRequiredService<IRecurringPlanService>().ActivateAsync(plan.ItemId, TestContext.Current.CancellationToken));
        Assert.True(activated.Succeeded, string.Join(" ", activated.Errors));

        return activated.Plan;
    }

    private sealed class Source : IRecurringPlanSource
    {
        private readonly Action<RecurringPlanRunContext> _prepare;

        public Source(Action<RecurringPlanRunContext> prepare)
        {
            _prepare = prepare;
        }

        public string Name => "Test";

        public int Written { get; private set; }

        public Task PrepareAsync(RecurringPlanRunContext context, CancellationToken cancellationToken = default)
        {
            _prepare(context);

            return Task.CompletedTask;
        }

        public Task InvoicingAsync(RecurringPlanRunContext context, CancellationToken cancellationToken = default)
        {
            Written++;

            return Task.CompletedTask;
        }
    }
}
