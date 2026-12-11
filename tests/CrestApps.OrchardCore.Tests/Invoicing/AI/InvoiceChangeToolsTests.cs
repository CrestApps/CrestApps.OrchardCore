using System.Text.Json;
using CrestApps.OrchardCore.Invoicing.AI;
using CrestApps.OrchardCore.Invoicing.Core;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Invoicing.AI;

/// <summary>
/// The invoice change tools do what the invoice pages do: a draft is changed or deleted (never an issued invoice), an
/// open invoice is revised, a written-off one reinstated, a draft credit note deleted, a statement read, and an invoice
/// e-mailed again, or a draft issued and sent when the settings say sending issues it. An invoice's own terms are never
/// shown.
/// </summary>
public sealed class InvoiceChangeToolsTests
{
    private readonly InvoicingCreditToolContext _context = new();

    [Fact]
    public async Task UpdateDraftInvoice_IsRefused_WithoutThePermission()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var draft = await harness.CreateDraftAsync();

        // Act
        var answer = await _context.InvokeAsync(harness, new UpdateDraftInvoiceTool(), new() { ["invoice"] = draft.ItemId, ["reference"] = "R-1" }, InvoicingCreditToolContext.AllBut(InvoicingPermissions.ManageInvoices));

        // Assert
        Assert.Contains("not allowed", answer, StringComparison.Ordinal);
        Assert.Null((await harness.FindInvoiceAsync(draft.ItemId)).Reference);
    }

    [Fact]
    public async Task UpdateDraftInvoice_KeepsASavedLineById_AddsANewOne_AndNeverShowsTheTerms()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var draft = await harness.CreateDraftAsync(invoice => invoice.Terms = "Pay to account 12345678, routing 021000021.");

        // Act
        var answer = await _context.InvokeAsync(harness, new UpdateDraftInvoiceTool(), new()
        {
            ["invoice"] = draft.ItemId,
            ["reference"] = "PO-77",
            ["lines"] = JsonSerializer.SerializeToElement(new object[]
            {
                new { id = "line-1", quantity = 3m },
                new { description = "Travel", unitPrice = 20m },
            }),
        });

        // Assert
        var stored = await harness.FindInvoiceAsync(draft.ItemId);

        Assert.Equal(170m, JsonElement.Parse(answer).GetProperty("total").GetDecimal());
        Assert.True(JsonElement.Parse(answer).GetProperty("hasTerms").GetBoolean());
        Assert.DoesNotContain("12345678", answer, StringComparison.Ordinal);
        Assert.Equal([("line-1", "Consulting", 3m), (stored.Lines[1].Id, "Travel", 1m)], stored.Lines.Select(line => (line.Id, line.Name, line.Quantity)));
        Assert.Equal("PO-77", stored.Reference);
        Assert.Equal("Pay to account 12345678, routing 021000021.", stored.Terms);
    }

    [Fact]
    public async Task IssuedInvoice_IsNeitherChanged_NorDeleted()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var issued = await InvoicingCreditToolContext.IssueInvoiceAsync(harness);

        // Act
        var changed = await _context.InvokeAsync(harness, new UpdateDraftInvoiceTool(), new() { ["invoice"] = issued.Number, ["reference"] = "X" });
        var deleted = await _context.InvokeAsync(harness, new DeleteDraftInvoiceTool(), new() { ["invoice"] = issued.ItemId });

        // Assert
        Assert.StartsWith("Nothing was changed: invoice", changed);
        Assert.Equal("Nothing was deleted: only a draft can be deleted. Void an issued invoice instead.", deleted);
        Assert.Equal(InvoiceStatus.Open, (await harness.FindInvoiceAsync(issued.ItemId)).Status);
    }

    [Fact]
    public async Task DeleteDraftInvoice_DeletesADraft()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var draft = await harness.CreateDraftAsync();

        // Act
        var answer = await _context.InvokeAsync(harness, new DeleteDraftInvoiceTool(), new() { ["invoice"] = draft.ItemId });

        // Assert
        Assert.True(JsonElement.Parse(answer).GetProperty("deleted").GetBoolean());
        Assert.Null(await harness.FindInvoiceAsync(draft.ItemId));
    }

    [Fact]
    public async Task ReviseInvoice_DraftsARevision_AndNeedsIssueInvoices()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var issued = await InvoicingCreditToolContext.IssueInvoiceAsync(harness);

        // Act
        var denied = await _context.InvokeAsync(harness, new ReviseInvoiceTool(), new() { ["invoice"] = issued.Number }, InvoicingCreditToolContext.AllBut(InvoicingPermissions.IssueInvoices));
        var answer = await _context.InvokeAsync(harness, new ReviseInvoiceTool(), new() { ["invoice"] = issued.Number });

        // Assert
        var revision = await harness.FindInvoiceAsync(JsonElement.Parse(answer).GetProperty("revisionId").GetString());

        Assert.Contains("not allowed", denied, StringComparison.Ordinal);
        Assert.Equal((InvoiceStatus.Draft, issued.ItemId), (revision.Status, revision.RevisionOfId));
    }

    [Fact]
    public async Task ReinstateInvoice_MakesAWrittenOffInvoiceOwedAgain()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var issued = await InvoicingCreditToolContext.IssueInvoiceAsync(harness);
        var writtenOff = await harness.RunAsync(commands => commands.WriteOffAsync(issued.ItemId, "Customer went quiet.", TestContext.Current.CancellationToken));
        Assert.True(writtenOff.Succeeded, string.Join(" ", writtenOff.Errors));

        // Act
        var noReason = await _context.InvokeAsync(harness, new ReinstateInvoiceTool(), new() { ["invoice"] = issued.Number, ["reason"] = "" });
        var answer = await _context.InvokeAsync(harness, new ReinstateInvoiceTool(), new() { ["invoice"] = issued.Number, ["reason"] = "Customer paid a part." });

        // Assert
        Assert.StartsWith("Nothing was changed: give the reason", noReason);
        Assert.Equal(100m, JsonElement.Parse(answer).GetProperty("amountDue").GetDecimal());
        Assert.Equal(InvoiceStatus.Open, (await harness.FindInvoiceAsync(issued.ItemId)).Status);
    }

    [Fact]
    public async Task DeleteDraftCreditNote_DeletesADraftCreditNote()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var issued = await InvoicingCreditToolContext.IssueInvoiceAsync(harness);
        var draft = await harness.InScopeAsync(services => services.GetRequiredService<ICreditNoteCommandService>().CreateDraftAsync(issued.ItemId, TestContext.Current.CancellationToken));
        Assert.True(draft.Succeeded, string.Join(" ", draft.Errors));

        // Act
        var denied = await _context.InvokeAsync(harness, new DeleteDraftCreditNoteTool(), new() { ["creditNote"] = draft.CreditNote.ItemId }, InvoicingCreditToolContext.AllBut(InvoicingPermissions.ManageCreditNotes));
        var answer = await _context.InvokeAsync(harness, new DeleteDraftCreditNoteTool(), new() { ["creditNote"] = draft.CreditNote.ItemId });

        // Assert
        Assert.Contains("not allowed", denied, StringComparison.Ordinal);
        Assert.True(JsonElement.Parse(answer).GetProperty("deleted").GetBoolean());
        Assert.Null(await harness.InScopeAsync(services => services.GetRequiredService<ICreditNoteStore>().FindByIdAsync(draft.CreditNote.ItemId, TestContext.Current.CancellationToken).AsTask()));
    }

    [Fact]
    public async Task GetCustomerStatement_ReadsTheOpenItems_OfACustomer()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var draft = await harness.CreateDraftAsync(invoice => invoice.BillTo.Party = new PartyRef(PartyKinds.Customer, "c-1"));
        var issued = await harness.RunAsync(commands => commands.IssueAsync(draft.ItemId, TestContext.Current.CancellationToken));
        Assert.True(issued.Succeeded, string.Join(" ", issued.Errors));

        // Act
        var answer = await _context.InvokeAsync(harness, new GetCustomerStatementTool(), new() { ["customer"] = "Customer:c-1" });

        // Assert
        var json = JsonElement.Parse(answer);

        Assert.Equal(100m, json.GetProperty("closingBalance").GetDecimal());
        Assert.Equal(issued.Invoice.Number, Assert.Single(json.GetProperty("openItems").EnumerateArray()).GetProperty("number").GetString());
    }

    [Fact]
    public async Task SendInvoiceReminder_IssuesAndSendsADraft_ToTheAddressesGiven()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var draft = await harness.CreateDraftAsync();

        // Act
        var answer = await _context.InvokeAsync(harness, new SendInvoiceReminderTool(), new()
        {
            ["invoice"] = draft.ItemId,
            ["to"] = "billing@fabrikam.example",
            ["cc"] = new[] { "owner@fabrikam.example" },
        });

        // Assert
        var json = JsonElement.Parse(answer);

        Assert.True(json.GetProperty("issued").GetBoolean());
        Assert.Equal(InvoiceStatus.Open, (await harness.FindInvoiceAsync(draft.ItemId)).Status);
        Assert.Equal("billing@fabrikam.example", Assert.Single(harness.Emails).Email.To);
    }

    [Fact]
    public async Task SendInvoiceReminder_RefusesADraft_WhenSendingDoesNotIssue_OrWithoutIssueInvoices()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync(new InvoicingSettings { IssueOnSend = false, DefaultCurrency = "USD" });
        await using var issuing = await InvoicingTestHarness.CreateAsync();
        var draft = await harness.CreateDraftAsync();
        var other = await issuing.CreateDraftAsync();

        // Act
        var refused = await _context.InvokeAsync(harness, new SendInvoiceReminderTool(), new() { ["invoice"] = draft.ItemId });
        var denied = await _context.InvokeAsync(issuing, new SendInvoiceReminderTool(), new() { ["invoice"] = other.ItemId }, InvoicingCreditToolContext.AllBut(InvoicingPermissions.IssueInvoices));
        var badAddress = await _context.InvokeAsync(issuing, new SendInvoiceReminderTool(), new() { ["invoice"] = other.ItemId, ["to"] = "not an address" });

        // Assert
        Assert.StartsWith("Nothing was sent: the invoice is a draft", refused);
        Assert.Contains("not allowed", denied, StringComparison.Ordinal);
        Assert.StartsWith("Nothing was sent: give to as one e-mail address", badAddress);
        Assert.Empty(harness.Emails);
        Assert.Empty(issuing.Emails);
        Assert.Equal(InvoiceStatus.Draft, (await issuing.FindInvoiceAsync(other.ItemId)).Status);
    }
}
