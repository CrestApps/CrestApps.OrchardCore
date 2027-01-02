using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Invoicing.AI;
using CrestApps.OrchardCore.Invoicing.AI.Batches;
using CrestApps.OrchardCore.Invoicing.AI.Calls;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Tests.Agent;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Invoicing.AI;

/// <summary>
/// A person is asked once about an exact list of invoices: the tool that acts takes only the token of that list, leaves out
/// an invoice that changed since and says so, and does nothing a second time.
/// </summary>
public sealed class InvoiceBatchToolTests
{
    private readonly InvoicingLifecycleToolContext _context = new();

    [Fact]
    public async Task ElevenOfTwelveReminders_GoOut_WhenOneInvoiceWasPaidInBetween()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var invoices = new List<Invoice>();

        for (var number = 0; number < 12; number++)
        {
            invoices.Add(await InvoicingLifecycleToolContext.IssueInvoiceAsync(harness, invoice => invoice.DueDate = new DateOnly(2026, 10, 1)));
        }

        var prepared = InvoicingLifecycleToolContext.Parse(await _context.InvokeAsync(harness, new PrepareInvoiceBatchTool(), new() { ["action"] = "remind" }));
        var token = prepared.GetProperty("previewToken").GetString();
        var card = await _context.InvokeAsync(harness, new ToolCallSentence<InvoiceCallDescriber>(SendInvoiceReminderTool.ToolName), new() { ["previewToken"] = token });
        var paid = invoices[4];

        await harness.InScopeAsync(async services =>
        {
            var manager = services.GetRequiredService<IInvoiceManager>();
            var invoice = await manager.FindByIdAsync(paid.ItemId, TestContext.Current.CancellationToken);

            invoice.AmountPaid = invoice.AmountDue;
            invoice.AmountDue = 0m;
            await manager.UpdateAsync(invoice, cancellationToken: TestContext.Current.CancellationToken);

            return invoice;
        });

        // Act
        var sent = InvoicingLifecycleToolContext.Parse(await _context.InvokeAsync(harness, new SendInvoiceReminderTool(), new() { ["previewToken"] = token }));
        var again = await _context.InvokeAsync(harness, new SendInvoiceReminderTool(), new() { ["previewToken"] = token });

        // Assert
        Assert.Equal(12, prepared.GetProperty("count").GetInt32());
        Assert.Equal(1200m, Assert.Single(prepared.GetProperty("totals").EnumerateArray()).GetProperty("total").GetDecimal());
        Assert.StartsWith("E-mail reminders of 12 invoices, which owe $1,200.00 USD in all. • INV-", card, StringComparison.Ordinal);
        Assert.Equal((12, 11), (sent.GetProperty("asked").GetInt32(), sent.GetProperty("done").GetInt32()));

        var left = Assert.Single(sent.GetProperty("leftOut").EnumerateArray());

        Assert.Equal((paid.Number, "it owes nothing now"), (left.GetProperty("invoice").GetString(), left.GetProperty("why").GetString()));
        Assert.Equal(11, harness.Emails.Count);
        Assert.StartsWith("Nothing was sent: the previewToken is not one prepareInvoiceBatch issued to you, or it was already used", again, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AListOfDrafts_IsIssuedAndSent_AndADraftChangedSinceIsLeftOut()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var first = await harness.CreateDraftAsync();
        var changed = await harness.CreateDraftAsync();
        var charging = await harness.CreateDraftAsync(invoice =>
        {
            invoice.AutoCharge = true;
            invoice.BillTo.Party = new PartyRef(PartyKinds.User, "user-9");
        });
        var prepared = InvoicingLifecycleToolContext.Parse(await _context.InvokeAsync(harness, new PrepareInvoiceBatchTool(), new()
        {
            ["action"] = "issueAndSend",
            ["invoices"] = new[] { first.ItemId, changed.ItemId, charging.ItemId, first.ItemId, "INV-9999" },
        }));
        var token = prepared.GetProperty("previewToken").GetString();

        await harness.InScopeAsync(async services =>
        {
            var manager = services.GetRequiredService<IInvoiceManager>();
            var invoice = await manager.FindByIdAsync(changed.ItemId, TestContext.Current.CancellationToken);

            invoice.Lines[0].UnitPrice = 75m;
            await manager.UpdateAsync(invoice, cancellationToken: TestContext.Current.CancellationToken);

            return invoice;
        });

        // Act
        var wrongTool = await _context.InvokeAsync(harness, new SendInvoiceReminderTool(), new() { ["previewToken"] = token });
        var both = await _context.InvokeAsync(harness, new IssueInvoiceTool(), new() { ["previewToken"] = token, ["send"] = true });
        var issued = InvoicingLifecycleToolContext.Parse(await _context.InvokeAsync(harness, new IssueInvoiceTool(), new() { ["previewToken"] = token }));

        // Assert
        Assert.Equal(2, prepared.GetProperty("count").GetInt32());
        Assert.Equal(["INV-9999", charging.ItemId], prepared.GetProperty("leftOut").EnumerateArray().Select(left => left.GetProperty("invoice").GetString()));
        Assert.Equal("Nothing was sent: this list was prepared for issueInvoice.", wrongTool);
        Assert.Equal("Nothing was issued: with the previewToken of a list, give no other argument.", both);
        Assert.Equal(1, issued.GetProperty("done").GetInt32());
        Assert.Equal("it changed since the list was shown", Assert.Single(issued.GetProperty("leftOut").EnumerateArray()).GetProperty("why").GetString());
        Assert.Equal(InvoiceStatus.Open, (await harness.FindInvoiceAsync(first.ItemId)).Status);
        Assert.Equal(InvoiceStatus.Draft, (await harness.FindInvoiceAsync(changed.ItemId)).Status);
        Assert.Equal("ap@fabrikam.example", Assert.Single(harness.Emails).Email.To);
    }

    [Fact]
    public async Task AnInvoiceThatWasIssuedButNotEmailed_IsNotCountedAsEmailed()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var draft = await harness.CreateDraftAsync();
        var prepared = InvoicingLifecycleToolContext.Parse(await _context.InvokeAsync(harness, new PrepareInvoiceBatchTool(), new() { ["action"] = "issueAndSend" }));

        harness.CanSendEmail = false;

        // Act
        var issued = InvoicingLifecycleToolContext.Parse(await _context.InvokeAsync(harness, new IssueInvoiceTool(), new() { ["previewToken"] = prepared.GetProperty("previewToken").GetString() }));
        var message = issued.GetProperty("message").GetString();

        // Assert
        Assert.Equal(InvoiceStatus.Open, (await harness.FindInvoiceAsync(draft.ItemId)).Status);
        Assert.StartsWith("1 of 1 draft invoices were issued, 0 of them e-mailed.", message, StringComparison.Ordinal);
        Assert.Contains("is no draft any more", message, StringComparison.Ordinal);
        Assert.DoesNotContain("Ask again with", message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AToken_WorksOnlyForThePersonTheListWasShownTo_AndForTenMinutes()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var draft = await harness.CreateDraftAsync(invoice => invoice.Totals = new DocumentTotals { Total = 100m });
        var prepared = InvoicingLifecycleToolContext.Parse(await _context.InvokeAsync(harness, new PrepareInvoiceBatchTool(), new() { ["action"] = "issue" }));
        var arguments = new Dictionary<string, object> { ["previewToken"] = prepared.GetProperty("previewToken").GetString() };
        var describe = new ToolCallSentence<InvoiceCallDescriber>(IssueInvoiceTool.TheName);

        // Act
        var card = await _context.InvokeAsync(harness, describe, new(arguments));
        var cardOfSomeoneElse = await _context.InvokeAsync(harness, describe, new(arguments), userId: "user-2", userName: "sam");
        var someoneElse = await _context.InvokeAsync(harness, new IssueInvoiceTool(), new(arguments), userId: "user-2", userName: "sam");
        var late = await _context.InvokeAsync(harness, new IssueInvoiceTool(), new(arguments), services: InvoicingLifecycleToolContext.Later(TimeSpan.FromMinutes(11)));

        // Assert
        Assert.Equal("Issue 1 draft invoice of $100.00 USD. It is owed from then on, and it is not e-mailed. • Fabrikam Ltd., $100.00 USD", card);
        Assert.StartsWith("This will be refused: the list is not known", cardOfSomeoneElse, StringComparison.Ordinal);
        Assert.StartsWith("Nothing was issued: the previewToken is not one", someoneElse, StringComparison.Ordinal);
        Assert.StartsWith("Nothing was issued: the previewToken expired", late, StringComparison.Ordinal);
        Assert.Equal(InvoiceStatus.Draft, (await harness.FindInvoiceAsync(draft.ItemId)).Status);
    }
}
