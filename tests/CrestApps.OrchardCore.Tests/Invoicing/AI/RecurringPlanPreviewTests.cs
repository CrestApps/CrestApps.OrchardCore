using System.Text.Json;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Customers.Models;
using CrestApps.OrchardCore.Customers.Services;
using CrestApps.OrchardCore.Invoicing.AI;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Moq;

namespace CrestApps.OrchardCore.Tests.Invoicing.AI;

/// <summary>
/// The preview of a recurring plan says what its runs then bill, to the cent and to whom, and its token is good for nothing
/// else; what the runs' observers write is kept.
/// </summary>
public sealed class RecurringPlanPreviewTests
{
    private static readonly PartyRef _customer = new(PartyKinds.Customer, "customer-1");

    private readonly InvoicingCreditToolContext _context = new();

    [Fact]
    public async Task ThePreview_HasThePriceRisesAndCharges_OfEachRun_AndTheRunsBillTheSame()
    {
        // Arrange: three runs are due, each 10% dearer than the one before, and two charges wait to be billed.
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var planId = await AddPlanAsync(harness, plan =>
        {
            plan.StartDate = new DateOnly(2026, 9, 1);
            plan.PriceIncreasePercent = 10m;
            plan.PriceIncreaseEveryRuns = 1;
            plan.BillUnbilledCharges = true;
        });
        await AddChargeAsync(harness, "Visit in September", 40m, new DateOnly(2026, 9, 20));
        await AddChargeAsync(harness, "Visit on Monday", 5m, new DateOnly(2026, 11, 9));
        await InvokeAsync(harness, new ActivateRecurringPlanTool(), TokenOf(await PreviewAsync(harness, "activate", planId), planId));

        // Act
        var preview = await PreviewAsync(harness, "run");
        var afterPreview = await harness.InScopeAsync(services => services.GetRequiredService<IInvoiceManager>().PageAsync(1, 10, new InvoiceQuery(), TestContext.Current.CancellationToken));
        var run = await InvokeAsync(harness, new RunRecurringPlanNowTool(), TokenOf(preview));

        // Assert
        var plan = preview.GetProperty("plans")[0];
        var due = plan.GetProperty("runsDueNow").EnumerateArray().Select(item => (item.GetProperty("date").GetString(), item.GetProperty("total").GetDecimal())).ToList();

        Assert.Equal([("2026-09-01", 100m), ("2026-10-01", 150m), ("2026-11-01", 121m)], due);
        Assert.Equal(["Hosting", "Visit in September"], plan.GetProperty("runsDueNow")[1].GetProperty("lines").EnumerateArray().Select(line => line.GetProperty("description").GetString()));
        Assert.Equal(("2026-12-01", 138.1m), (plan.GetProperty("nextRun").GetProperty("date").GetString(), plan.GetProperty("nextRun").GetProperty("total").GetDecimal()));
        Assert.Equal("what the customer is charged until then", plan.GetProperty("nextRunAlsoBills").GetString());
        Assert.Equal(371m, preview.GetProperty("totalsDueNow")[0].GetProperty("total").GetDecimal());
        Assert.Empty(afterPreview.Entries);
        Assert.Equal(due, run.GetProperty("invoices").EnumerateArray().Select(invoice => (invoice.GetProperty("issueDate").GetString(), invoice.GetProperty("total").GetDecimal())));
    }

    [Fact]
    public async Task AChargeAddedAfterThePreview_IsNotBilledWithItsToken()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var planId = await AddPlanAsync(harness, plan => plan.BillUnbilledCharges = true);
        await InvokeAsync(harness, new ActivateRecurringPlanTool(), TokenOf(await PreviewAsync(harness, "activate", planId), planId));

        var preview = await PreviewAsync(harness, "run");
        await AddChargeAsync(harness, "Emergency visit", 900m, new DateOnly(2026, 10, 30));

        // Act
        var refused = await _context.InvokeAsync(harness, new RunRecurringPlanNowTool(), TokenOf(preview));

        // Assert
        Assert.StartsWith("Nothing was run: the previewToken was issued for other arguments, or something changed", refused, StringComparison.Ordinal);
        Assert.Equal(1000m, (await PreviewAsync(harness, "run")).GetProperty("totalsDueNow")[0].GetProperty("total").GetDecimal());
    }

    [Fact]
    public async Task TheAddressOnFile_IsShown_WhenThePlanHasNone()
    {
        // Arrange
        var profiles = new Mock<IPartyBillingProfileService>();
        profiles.Setup(service => service.GetAsync(_customer, It.IsAny<CancellationToken>())).ReturnsAsync(() => new PartyBillingProfile
        {
            Party = _customer,
            Contact = new ContactInfo { Name = "Fabrikam Ltd.", Email = "billing@fabrikam.example" },
            CopyTo = ["boss@fabrikam.example"],
        });
        await using var harness = await InvoicingTestHarness.CreateAsync(configureServices: services => services.Replace(ServiceDescriptor.Singleton(profiles.Object)));
        var planId = await AddPlanAsync(harness, plan =>
        {
            plan.Mode = RecurringPlanMode.IssueAndSend;
            plan.BillTo.Contact = null;
        });

        // Act
        var plan = (await PreviewAsync(harness, "activate", planId)).GetProperty("plans")[0];
        var stored = await harness.InScopeAsync(services => services.GetRequiredService<IRecurringPlanManager>().FindByIdAsync(planId, TestContext.Current.CancellationToken).AsTask());

        // Assert
        Assert.Equal(("Fabrikam Ltd.", "billing@fabrikam.example", "boss@fabrikam.example"), (plan.GetProperty("customer").GetString(), plan.GetProperty("customerEmail").GetString(), plan.GetProperty("copyTo")[0].GetString()));
        Assert.Null(stored.BillTo.Contact?.Email);
    }

    [Fact]
    public async Task ARunWithNothingToBill_OrAnApproval_IsANote_AndNoProblem()
    {
        // Arrange: one plan follows an agreement with nothing due, the other makes an invoice above the approval amount.
        var source = new Mock<IRecurringPlanSource>();
        source.SetupGet(value => value.Name).Returns("Agreement");
        source.Setup(value => value.PrepareAsync(It.IsAny<RecurringPlanRunContext>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        await using var harness = await InvoicingTestHarness.CreateAsync(
            new InvoicingSettings { ApprovalThreshold = 80m },
            configureServices: services => services.AddSingleton(source.Object));
        var empty = await AddPlanAsync(harness, plan => plan.Source = "Agreement");
        var large = await AddPlanAsync(harness);

        foreach (var id in new[] { empty, large })
        {
            await harness.InScopeAsync(services => services.GetRequiredService<IRecurringPlanService>().ActivateAsync(id, TestContext.Current.CancellationToken));
        }

        // Act
        var preview = await PreviewAsync(harness, "run");
        var run = await InvokeAsync(harness, new RunRecurringPlanNowTool(), TokenOf(preview));

        // Assert
        var plans = preview.GetProperty("plans").EnumerateArray().ToDictionary(plan => plan.GetProperty("id").GetString(), plan => plan.GetProperty("runsDueNow")[0]);

        Assert.Equal("There was nothing to bill.", plans[empty].GetProperty("noInvoice").GetString());
        Assert.True(plans[large].GetProperty("needsApproval").GetBoolean());
        Assert.Equal("pendingApproval", Assert.Single(run.GetProperty("invoices").EnumerateArray()).GetProperty("status").GetString());
        Assert.False(run.TryGetProperty("problems", out var problems) && problems.ValueKind == JsonValueKind.Array);
        Assert.Equal(new[] { empty, large }.Order(StringComparer.Ordinal), run.GetProperty("notes").EnumerateArray().Select(note => note.GetProperty("planId").GetString()).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task ChargesOfARunThatFails_AreBilledByTheNextOne_InThePreviewToo()
    {
        // Arrange: what the plan follows refuses the run of October, whose charge the run of November then takes.
        var source = new Mock<IRecurringPlanSource>();
        source.SetupGet(value => value.Name).Returns("Agreement");
        source.Setup(value => value.PrepareAsync(It.IsAny<RecurringPlanRunContext>(), It.IsAny<CancellationToken>()))
            .Callback((RecurringPlanRunContext context, CancellationToken _) =>
            {
                context.Invoice.Lines.Add(new DocumentLine { Id = "line", Name = "Hosting", Quantity = 1m, UnitPrice = 100m });

                if (context.Occurrence == new DateOnly(2026, 10, 1))
                {
                    context.Invoice.Number = "TAKEN";
                }
            })
            .Returns(Task.CompletedTask);
        await using var harness = await InvoicingTestHarness.CreateAsync(configureServices: services => services.AddSingleton(source.Object));
        var planId = await AddPlanAsync(harness, plan =>
        {
            plan.Source = "Agreement";
            plan.StartDate = new DateOnly(2026, 10, 1);
            plan.BillUnbilledCharges = true;
        });
        await AddChargeAsync(harness, "Visit in September", 40m, new DateOnly(2026, 9, 20));
        await harness.InScopeAsync(services => services.GetRequiredService<IRecurringPlanService>().ActivateAsync(planId, TestContext.Current.CancellationToken));

        // Act
        var preview = await harness.InScopeAsync(async services =>
        {
            var plan = await services.GetRequiredService<IRecurringPlanManager>().FindByIdAsync(planId, TestContext.Current.CancellationToken);

            return await services.GetRequiredService<IRecurringPlanService>().PreviewRunsAsync(plan, [new DateOnly(2026, 10, 1), new DateOnly(2026, 11, 1)], TestContext.Current.CancellationToken);
        });

        // Assert
        Assert.Null(preview[0].Invoice);
        Assert.True(preview[1].Invoice is not null, preview[1].Message);
        Assert.Contains(preview[1].Invoice.Lines, line => (line.Description ?? line.Name) == "Visit in September");
    }

    [Fact]
    public async Task APlanThatCannotBeWorkedOut_IsSaid_AndTheOthersAreShownAndRun()
    {
        // Arrange
        var source = new Mock<IRecurringPlanSource>();
        source.SetupGet(value => value.Name).Returns("Agreement");
        source.Setup(value => value.PrepareAsync(It.IsAny<RecurringPlanRunContext>(), It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("No record."));
        await using var harness = await InvoicingTestHarness.CreateAsync(configureServices: services => services.AddLogging().AddSingleton(source.Object));
        var broken = await AddPlanAsync(harness, plan => plan.Source = "Agreement");

        await harness.InScopeAsync(services => services.GetRequiredService<IRecurringPlanService>().ActivateAsync(broken, TestContext.Current.CancellationToken));

        // Act
        var alone = await PreviewAsync(harness, "run");
        var good = await AddPlanAsync(harness);

        await harness.InScopeAsync(services => services.GetRequiredService<IRecurringPlanService>().ActivateAsync(good, TestContext.Current.CancellationToken));

        var preview = await PreviewAsync(harness, "run");
        var run = await InvokeAsync(harness, new RunRecurringPlanNowTool(), TokenOf(preview));

        // Assert
        Assert.False(alone.TryGetProperty("previewToken", out var token) && token.ValueKind == JsonValueKind.String);
        Assert.Equal(broken, Assert.Single(alone.GetProperty("problems").EnumerateArray()).GetProperty("planId").GetString());
        Assert.Equal(good, Assert.Single(preview.GetProperty("plans").EnumerateArray()).GetProperty("id").GetString());
        Assert.Equal(broken, Assert.Single(preview.GetProperty("problems").EnumerateArray()).GetProperty("planId").GetString());
        Assert.Equal(good, Assert.Single(run.GetProperty("invoices").EnumerateArray()).GetProperty("planId").GetString());
        Assert.Equal(broken, Assert.Single(run.GetProperty("problems").EnumerateArray()).GetProperty("planId").GetString());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WhatTheObserversOfARunWrite_IsKept(bool fromTheChat)
    {
        // Arrange: as a webhook is queued, each observer adds a record and leaves the save to the unit of work.
        await using var harness = await InvoicingTestHarness.CreateAsync(configureServices: services => services
            .AddScoped<WritingObserver>()
            .AddScoped<IRecurringPlanObserver>(provider => provider.GetRequiredService<WritingObserver>())
            .AddScoped<IInvoiceObserver>(provider => provider.GetRequiredService<WritingObserver>()));
        var planId = await AddPlanAsync(harness);
        await InvokeAsync(harness, new ActivateRecurringPlanTool(), TokenOf(await PreviewAsync(harness, "activate", planId), planId));

        // Act
        if (fromTheChat)
        {
            await InvokeAsync(harness, new RunRecurringPlanNowTool(), TokenOf(await PreviewAsync(harness, "run")));
        }
        else
        {
            await harness.InScopeAsync(services => services.GetRequiredService<IRecurringPlanService>().RunDueAsync(new DateOnly(2026, 11, 13), TestContext.Current.CancellationToken));
        }

        // Assert
        var written = await harness.InScopeAsync(services => services.GetRequiredService<IBillingService>().ListUnbilledAsync(
            CrestApps.OrchardCore.Invoicing.Core.Services.ChargesBillableSource.SourceType,
            new BillableQuery { Party = _customer, Currency = "USD" },
            TestContext.Current.CancellationToken));

        Assert.Equal(["Generated", "Issued"], written.Select(item => item.Description).Order(StringComparer.Ordinal));
    }

    private Task<JsonElement> PreviewAsync(InvoicingTestHarness harness, string action, string planId = null)
        => InvokeAsync(harness, new PreviewRecurringPlanTool(), new() { ["action"] = action, ["planId"] = planId });

    private async Task<JsonElement> InvokeAsync(InvoicingTestHarness harness, AIFunction tool, Dictionary<string, object> values)
    {
        var answer = await _context.InvokeAsync(harness, tool, values);

        Assert.True(answer.StartsWith('{'), answer);

        return JsonSerializer.Deserialize<JsonElement>(answer);
    }

    private static Dictionary<string, object> TokenOf(JsonElement preview, string planId = null)
    {
        var values = new Dictionary<string, object> { ["previewToken"] = preview.GetProperty("previewToken").GetString() };

        if (planId is not null)
        {
            values["planId"] = planId;
        }

        return values;
    }

    private static Task<string> AddPlanAsync(InvoicingTestHarness harness, Action<RecurringPlan> configure = null)
        => harness.InScopeAsync(async services =>
        {
            var manager = services.GetRequiredService<IRecurringPlanManager>();
            var plan = await manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

            plan.Name = "Hosting";
            plan.Rule = "FREQ=MONTHLY";
            plan.StartDate = new DateOnly(2026, 11, 1);
            plan.Mode = RecurringPlanMode.Issue;
            plan.Currency = "USD";
            plan.BillTo = new DocumentParty { Party = _customer, Contact = new ContactInfo { Name = "Fabrikam Ltd.", Email = "ap@fabrikam.example" } };
            plan.Lines.Add(new DocumentLine { Id = "line-1", Name = "Hosting", Quantity = 1m, UnitPrice = 100m });
            configure?.Invoke(plan);

            await manager.CreateAsync(plan, TestContext.Current.CancellationToken);

            return plan.ItemId;
        });

    private static Task<BillableItem> AddChargeAsync(InvoicingTestHarness harness, string description, decimal cost, DateOnly date)
        => harness.InScopeAsync(services => CreateChargeAsync(services.GetRequiredService<IBillableItemManager>(), description, cost, date));

    private static async Task<BillableItem> CreateChargeAsync(IBillableItemManager manager, string description, decimal cost, DateOnly date)
    {
        var item = await manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

        item.Party = _customer;
        item.PartyName = "Fabrikam Ltd.";
        item.Description = description;
        item.Date = date;
        item.UnitCost = cost;
        item.Currency = "USD";

        await manager.CreateAsync(item, TestContext.Current.CancellationToken);

        return item;
    }

    private sealed class WritingObserver : IRecurringPlanObserver, IInvoiceObserver
    {
        private readonly IBillableItemManager _items;

        public WritingObserver(IBillableItemManager items)
        {
            _items = items;
        }

        public Task GeneratedAsync(RecurringPlan plan, Invoice invoice, RecurringPlanRun run, CancellationToken cancellationToken = default)
            => CreateChargeAsync(_items, "Generated", 1m, new DateOnly(2026, 11, 13));

        public Task IssuedAsync(Invoice invoice, CancellationToken cancellationToken = default)
            => CreateChargeAsync(_items, "Issued", 1m, new DateOnly(2026, 11, 13));
    }
}
