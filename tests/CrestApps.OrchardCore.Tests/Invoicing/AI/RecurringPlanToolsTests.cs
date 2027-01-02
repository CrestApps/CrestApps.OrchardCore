using System.Text.Json;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Invoicing.AI;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace CrestApps.OrchardCore.Tests.Invoicing.AI;

/// <summary>
/// The recurring plan tools do what the plan's page does: a plan is added as a draft, bills nothing until it is started,
/// bills each due run once, and only what a call gives is changed.
/// </summary>
public sealed class RecurringPlanToolsTests
{
    private static readonly PartyRef _account = new(PartyKinds.Account, "account-7");

    private readonly InvoicingCreditToolContext _context = new();

    [Fact]
    public async Task APlanAddedFromTheChat_BillsItsDueRunOnce_AfterItIsStarted()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();

        // Act
        var saved = await InvokeAsync(harness, new SaveRecurringInvoicePlanTool(), NewPlan());
        var planId = saved.GetProperty("id").GetString();
        var beforeItStarts = await InvokeAsync(harness, new RunRecurringPlanNowTool(), []);
        var started = await InvokeAsync(harness, new ActivateRecurringPlanTool(), new() { ["planId"] = planId });
        var run = await InvokeAsync(harness, new RunRecurringPlanNowTool(), []);
        var again = await InvokeAsync(harness, new RunRecurringPlanNowTool(), []);

        // Assert: started on 1 November with today the 13th, so November's run is due and December's isn't.
        Assert.Equal(("draft", 250m, "FREQ=MONTHLY"), (saved.GetProperty("status").GetString(), saved.GetProperty("totalPerRun").GetDecimal(), saved.GetProperty("rule").GetString()));
        Assert.Equal(0, beforeItStarts.GetProperty("invoiceCount").GetInt32());
        Assert.Equal(("active", "2026-11-01"), (started.GetProperty("status").GetString(), started.GetProperty("nextRunDate").GetString()));
        Assert.Equal(1, run.GetProperty("invoiceCount").GetInt32());
        Assert.Equal(("open", "2026-11-01", 250m), (run.GetProperty("invoices")[0].GetProperty("status").GetString(), run.GetProperty("invoices")[0].GetProperty("issueDate").GetString(), run.GetProperty("invoices")[0].GetProperty("total").GetDecimal()));
        Assert.Equal((0, "No run was due, so no invoice was made."), (again.GetProperty("invoiceCount").GetInt32(), again.GetProperty("message").GetString()));
        Assert.Equal(1, await CountInvoicesAsync(harness));
        Assert.Equal(new DateOnly(2026, 12, 1), (await FindAsync(harness, planId)).NextRunDate);
    }

    [Fact]
    public async Task SavingAPlan_ChangesOnlyWhatIsGiven()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var planId = await AddPlanAsync(harness, plan =>
        {
            plan.Rule = "FREQ=MONTHLY;BYMONTHDAY=1,15";
            plan.PurchaseOrderNumber = "PO-9";
            plan.Lines.Add(new DocumentLine { Id = "line-2", Name = "Support", Quantity = 1m, UnitPrice = 40m });
        });

        // Act: the price of the first line goes up, and the second is left out.
        await InvokeAsync(harness, new SaveRecurringInvoicePlanTool(), new() { ["planId"] = planId, ["lines"] = Json("""[{ "id": "line-1", "unitPrice": 120 }]"""), ["notes"] = "From December on" });

        // Assert
        var plan = await FindAsync(harness, planId);
        var line = Assert.Single(plan.Lines);

        Assert.Equal(("line-1", "Hosting", 3m, 120m, "hosting-tax"), (line.Id, line.Name, line.Quantity, line.UnitPrice, line.TaxCategoryCode));
        Assert.Equal(("FREQ=MONTHLY;BYMONTHDAY=1,15", "PO-9", "From December on", 360m), (plan.Rule, plan.PurchaseOrderNumber, plan.Notes, plan.Totals.Total));
        Assert.Equal("ap@fabrikam.example", plan.BillTo.Contact.Email);
    }

    [Fact]
    public async Task ARefusedChange_LeavesThePlanAsItWas()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var planId = await AddPlanAsync(harness);

        // Act: what fails only once the plan was worked out, then a good change in the same message.
        var (refused, interval, twice) = await _context.InMessageAsync(harness, async invoke => (
            await invoke(new SaveRecurringInvoicePlanTool(), new() { ["planId"] = planId, ["name"] = "Changed", ["endDate"] = "2026-01-01" }),
            await invoke(new SaveRecurringInvoicePlanTool(), new() { ["planId"] = planId, ["interval"] = 0 }),
            await invoke(new SaveRecurringInvoicePlanTool(), new() { ["planId"] = planId, ["rule"] = "FREQ=DAILY", ["frequency"] = "weekly" })));
        await InvokeAsync(harness, new SaveRecurringInvoicePlanTool(), new() { ["planId"] = planId, ["frequency"] = "yearly" });

        // Assert
        Assert.Equal("Nothing was saved: The plan can't end before it starts.", refused);
        Assert.Equal("Nothing was saved: interval is a whole number from 1 to 99.", interval);
        Assert.Equal("Nothing was saved: give either frequency with interval, or rule.", twice);

        var plan = await FindAsync(harness, planId);

        Assert.Equal(("Hosting", "FREQ=YEARLY", (DateOnly?)null), (plan.Name, plan.Rule, plan.EndDate));
    }

    [Fact]
    public async Task ACanceledPlan_MakesNothingMore_AndIsNotChanged()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var planId = await AddPlanAsync(harness);

        await InvokeAsync(harness, new ActivateRecurringPlanTool(), new() { ["planId"] = planId });

        // Act
        var canceled = await InvokeAsync(harness, new CancelRecurringPlanTool(), new() { ["planId"] = planId });
        var changed = await _context.InvokeAsync(harness, new SaveRecurringInvoicePlanTool(), new() { ["planId"] = planId, ["name"] = "Again" });
        var run = await InvokeAsync(harness, new RunRecurringPlanNowTool(), new() { ["planId"] = planId });
        var startedAgain = await _context.InvokeAsync(harness, new ActivateRecurringPlanTool(), new() { ["planId"] = planId });

        // Assert
        Assert.Equal("canceled", canceled.GetProperty("status").GetString());
        Assert.StartsWith("Nothing was saved: the plan is canceled", changed, StringComparison.Ordinal);
        Assert.Contains("Only an active plan makes invoices.", run.GetProperty("problems")[0].ToString(), StringComparison.Ordinal);
        Assert.Equal("Nothing was started: Only a draft plan can be started.", startedAgain);
        Assert.Equal(0, await CountInvoicesAsync(harness));
    }

    [Theory]
    [InlineData("save")]
    [InlineData("activate")]
    [InlineData("cancel")]
    public async Task APlanThatFollowsAnotherRecord_IsNotChanged(string tool)
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var planId = await AddPlanAsync(harness, plan => plan.Source = "Agreement");
        var source = Mock.Of<IRecurringPlanSource>(candidate => candidate.Name == "Agreement");
        AIFunction function = tool switch
        {
            "save" => new SaveRecurringInvoicePlanTool(),
            "activate" => new ActivateRecurringPlanTool(),
            _ => new CancelRecurringPlanTool(),
        };

        // Act
        var answer = await _context.InvokeAsync(harness, function, new() { ["planId"] = planId }, services: new Dictionary<Type, object> { [typeof(IEnumerable<IRecurringPlanSource>)] = new[] { source } });

        // Assert
        Assert.Contains("follows the record it bills", answer, StringComparison.Ordinal);
        Assert.Equal(RecurringPlanStatus.Draft, (await FindAsync(harness, planId)).Status);
    }

    [Fact]
    public async Task BillingAnotherCustomer_KeepsNothingOfTheOneBefore()
    {
        // Arrange: the customer billed from now on has no e-mail address on file.
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var planId = await AddPlanAsync(harness, plan =>
        {
            plan.BillTo.TaxId = "US-1";
            plan.BillTo.CopyTo = ["boss@fabrikam.example"];
        });
        var directory = new Mock<IPartyDirectory>();

        directory.Setup(service => service.GetNameAsync(_account, It.IsAny<CancellationToken>())).ReturnsAsync("Contoso");
        directory.Setup(service => service.GetContactInfoAsync(_account, It.IsAny<CancellationToken>())).ReturnsAsync(new ContactInfo { Name = "Contoso" });

        var services = new Dictionary<Type, object> { [typeof(IPartyDirectory)] = directory.Object };

        // Act
        var unknown = await _context.InvokeAsync(harness, new SaveRecurringInvoicePlanTool(), new() { ["planId"] = planId, ["customer"] = "Account:nobody" }, services: services);
        await _context.InvokeAsync(harness, new SaveRecurringInvoicePlanTool(), new() { ["planId"] = planId, ["customer"] = _account.ToString() }, services: services);

        // Assert
        Assert.StartsWith("Nothing was saved: no customer is Account:nobody", unknown, StringComparison.Ordinal);

        var billTo = (await FindAsync(harness, planId)).BillTo;

        Assert.Equal((_account, "Contoso", null, null), (billTo.Party, billTo.Contact.Name, billTo.Contact.Email, billTo.TaxId));
        Assert.Empty(billTo.CopyTo);
    }

    private static Dictionary<string, object> NewPlan()
        => new()
        {
            ["name"] = "Hosting",
            ["customerName"] = "Fabrikam Ltd.",
            ["customerEmail"] = "ap@fabrikam.example",
            ["currency"] = "usd",
            ["frequency"] = "monthly",
            ["startDate"] = "2026-11-01",
            ["mode"] = "issue",
            ["lines"] = Json("""[{ "description": "Hosting", "quantity": 2, "unitPrice": 100 }, { "description": "Support", "unitPrice": "50" }]"""),
        };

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
            plan.BillTo = new DocumentParty { Contact = new ContactInfo { Name = "Fabrikam Ltd.", Email = "ap@fabrikam.example" } };
            plan.Lines.Add(new DocumentLine { Id = "line-1", Name = "Hosting", Quantity = 3m, UnitPrice = 100m, TaxCategoryCode = "hosting-tax" });
            configure?.Invoke(plan);

            await manager.CreateAsync(plan, TestContext.Current.CancellationToken);

            return plan.ItemId;
        });

    private async Task<JsonElement> InvokeAsync(InvoicingTestHarness harness, AIFunction tool, Dictionary<string, object> values)
    {
        var answer = await _context.InvokeAsync(harness, tool, values);

        Assert.True(answer.StartsWith('{'), answer);

        return Json(answer);
    }

    private static JsonElement Json(string text)
        => JsonSerializer.Deserialize<JsonElement>(text);

    private static Task<int> CountInvoicesAsync(InvoicingTestHarness harness)
        => harness.InScopeAsync(async services => (await services.GetRequiredService<IInvoiceManager>().PageAsync(1, 10, new InvoiceQuery(), TestContext.Current.CancellationToken)).Count);

    private static Task<RecurringPlan> FindAsync(InvoicingTestHarness harness, string id)
        => harness.InScopeAsync(services => services.GetRequiredService<IRecurringPlanStore>().FindByIdAsync(id, TestContext.Current.CancellationToken).AsTask());
}
