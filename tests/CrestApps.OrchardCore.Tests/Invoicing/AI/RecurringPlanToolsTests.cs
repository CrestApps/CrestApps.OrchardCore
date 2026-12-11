using System.Text.Json;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Invoicing.AI;
using CrestApps.OrchardCore.Invoicing.Core;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Invoicing.AI;

/// <summary>
/// The recurring plan tools do what the plan pages do, with Manage recurring invoices: a plan is saved through the
/// plan editor's own write, started, run, canceled, and deleted only while it is a draft.
/// </summary>
public sealed class RecurringPlanToolsTests
{
    private readonly InvoicingCreditToolContext _context = new();

    [Fact]
    public async Task SaveRecurringInvoicePlan_IsRefused_WithoutThePermission()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();

        // Act
        var answer = await _context.InvokeAsync(harness, new SaveRecurringInvoicePlanTool(), NewPlan(), InvoicingCreditToolContext.AllBut(InvoicingPermissions.ManageRecurringInvoices));

        // Assert
        Assert.Contains("not allowed", answer, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SaveRecurringInvoicePlan_AddsADraft_ThenChangesWhatEachRunDoes()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();

        // Act
        var added = await _context.InvokeAsync(harness, new SaveRecurringInvoicePlanTool(), NewPlan());
        var id = JsonElement.Parse(added).GetProperty("id").GetString();
        var changed = await _context.InvokeAsync(harness, new SaveRecurringInvoicePlanTool(), new() { ["plan"] = id, ["mode"] = "issueAndSend", ["interval"] = 3 });

        // Assert
        var plan = await FindAsync(harness, id);

        Assert.Equal("draft", JsonElement.Parse(added).GetProperty("status").GetString());
        Assert.Equal("issueAndSend", JsonElement.Parse(changed).GetProperty("mode").GetString());
        Assert.Equal((RecurringPlanStatus.Draft, RecurringPlanMode.IssueAndSend, "Hosting"), (plan.Status, plan.Mode, Assert.Single(plan.Lines).Name));
        Assert.Contains("INTERVAL=3", plan.Rule, StringComparison.Ordinal);
        Assert.Equal(100m, plan.Totals.Total);
    }

    [Fact]
    public async Task ActivateRecurringPlan_StartsADraft_AndDeleteRefusesAStartedPlan()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var id = JsonElement.Parse(await _context.InvokeAsync(harness, new SaveRecurringInvoicePlanTool(), NewPlan())).GetProperty("id").GetString();

        // Act
        var started = await _context.InvokeAsync(harness, new ActivateRecurringPlanTool(), new() { ["plan"] = id });
        var deleted = await _context.InvokeAsync(harness, new DeleteRecurringPlanTool(), new() { ["plan"] = id });

        // Assert
        Assert.Equal("active", JsonElement.Parse(started).GetProperty("status").GetString());
        Assert.StartsWith("Nothing was deleted: only a draft plan", deleted);
        Assert.Equal(RecurringPlanStatus.Active, (await FindAsync(harness, id)).Status);
    }

    [Fact]
    public async Task CancelRecurringPlan_EndsAStartedPlan()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var id = JsonElement.Parse(await _context.InvokeAsync(harness, new SaveRecurringInvoicePlanTool(), NewPlan())).GetProperty("id").GetString();
        await _context.InvokeAsync(harness, new ActivateRecurringPlanTool(), new() { ["plan"] = id });

        // Act
        var answer = await _context.InvokeAsync(harness, new CancelRecurringPlanTool(), new() { ["plan"] = id });

        // Assert
        Assert.Equal("canceled", JsonElement.Parse(answer).GetProperty("status").GetString());
        Assert.Equal(RecurringPlanStatus.Canceled, (await FindAsync(harness, id)).Status);
    }

    [Fact]
    public async Task DeleteRecurringPlan_DeletesADraft()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var id = JsonElement.Parse(await _context.InvokeAsync(harness, new SaveRecurringInvoicePlanTool(), NewPlan())).GetProperty("id").GetString();

        // Act
        var answer = await _context.InvokeAsync(harness, new DeleteRecurringPlanTool(), new() { ["plan"] = id });

        // Assert
        Assert.True(JsonElement.Parse(answer).GetProperty("deleted").GetBoolean());
        Assert.Null(await FindAsync(harness, id));
    }

    [Fact]
    public async Task RunRecurringPlanNow_SaysWhenNoRunIsDue()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var values = NewPlan();
        values["startDate"] = "2027-06-01";
        var id = JsonElement.Parse(await _context.InvokeAsync(harness, new SaveRecurringInvoicePlanTool(), values)).GetProperty("id").GetString();
        await _context.InvokeAsync(harness, new ActivateRecurringPlanTool(), new() { ["plan"] = id });

        // Act
        var answer = await _context.InvokeAsync(harness, new RunRecurringPlanNowTool(), new() { ["plan"] = id });

        // Assert
        var json = JsonElement.Parse(answer);

        Assert.Empty(json.GetProperty("invoices").EnumerateArray());
        Assert.Equal("No run was due today, so no invoice was made.", json.GetProperty("message").GetString());
    }

    private static Dictionary<string, object> NewPlan()
        => new()
        {
            ["name"] = "Monthly hosting",
            ["customerName"] = "Fabrikam Ltd.",
            ["customerEmail"] = "ap@fabrikam.example",
            ["currency"] = "USD",
            ["frequency"] = "Monthly",
            ["startDate"] = "2026-12-01",
            ["mode"] = "issue",
            ["lines"] = JsonSerializer.SerializeToElement(new object[] { new { description = "Hosting", unitPrice = 100m } }),
        };

    private static Task<RecurringPlan> FindAsync(InvoicingTestHarness harness, string id)
        => harness.InScopeAsync(services => services.GetRequiredService<IRecurringPlanStore>().FindByIdAsync(id, TestContext.Current.CancellationToken).AsTask());
}
