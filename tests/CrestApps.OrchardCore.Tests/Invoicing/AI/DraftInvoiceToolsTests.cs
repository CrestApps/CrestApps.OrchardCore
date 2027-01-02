using System.Text.Json;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Invoicing.AI;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.AI;
using Moq;

namespace CrestApps.OrchardCore.Tests.Invoicing.AI;

/// <summary>
/// The tools that work with invoices before they are issued: a draft is changed and deleted, an issued invoice is neither
/// and says how it is corrected, and a deposit is asked for and taken off.
/// </summary>
public sealed class DraftInvoiceToolsTests
{
    private static readonly PartyRef _customer = new(PartyKinds.User, "user-7");

    private readonly InvoicingCreditToolContext _context = new();

    [Fact]
    public async Task ChangingADraft_ChangesOnlyWhatIsGiven_AndKeepsWhatALineBills()
    {
        // Arrange: the first line bills work kept to bill later, which no field of the tool shows.
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var draft = await harness.CreateDraftAsync(invoice =>
        {
            invoice.Reference = "Job 12";
            invoice.Lines[0].SourceType = "time";
            invoice.Lines[0].SourceId = "entry-1";
        });

        // Act
        var answer = await InvokeAsync(harness, new UpdateDraftInvoiceTool(), new()
        {
            ["invoice"] = draft.ItemId,
            ["purchaseOrderNumber"] = "PO-44",
            ["lines"] = Json("""[{ "id": "line-1", "quantity": 3 }, { "description": "Travel", "unitPrice": 25.5 }]"""),
        });

        // Assert
        var invoice = await harness.FindInvoiceAsync(draft.ItemId);

        Assert.Equal(("draft", 175.5m), (answer.GetProperty("status").GetString(), answer.GetProperty("total").GetDecimal()));
        Assert.Equal(("Job 12", "PO-44", 175.5m, "ap@fabrikam.example"), (invoice.Reference, invoice.PurchaseOrderNumber, invoice.Totals.Total, invoice.BillTo.Contact.Email));
        Assert.Equal(("line-1", "Consulting", 3m, 50m, "entry-1"), (invoice.Lines[0].Id, invoice.Lines[0].Name, invoice.Lines[0].Quantity, invoice.Lines[0].UnitPrice, invoice.Lines[0].SourceId));
        Assert.Equal(("Travel", 1m, 25.5m), (invoice.Lines[1].Name, invoice.Lines[1].Quantity, invoice.Lines[1].UnitPrice));
        Assert.Equal(1, await harness.CountInvoiceDocumentsAsync(draft.ItemId));
    }

    [Theory]
    [InlineData("""[{ "id": "line-9" }]""", "there is no line with the id 'line-9'.")]
    [InlineData("""[{ "id": "line-1" }, { "id": "line-1" }]""", "the line 'line-1' is given twice.")]
    [InlineData("""[{ "unitPrice": 5 }]""", "every new line needs a description.")]
    [InlineData("""[{ "description": "Travel" }]""", "the line \"Travel\" needs a unit price.")]
    [InlineData("""[{ "description": "Travel", "unitPrice": 5, "quantity": 0 }]""", "the quantity of \"Travel\" must be more than zero.")]
    [InlineData("[]", "give lines as a list of 1 to 100 lines.")]
    public async Task LinesThatCannotBeRead_ChangeNothing(string lines, string expected)
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var draft = await harness.CreateDraftAsync();

        // Act
        var answer = await _context.InvokeAsync(harness, new UpdateDraftInvoiceTool(), new() { ["invoice"] = draft.ItemId, ["lines"] = Json(lines) });

        // Assert
        Assert.Equal($"Nothing was changed: {expected}", answer);
        Assert.Equal(2m, Assert.Single((await harness.FindInvoiceAsync(draft.ItemId)).Lines).Quantity);
    }

    [Fact]
    public async Task AnIssuedInvoice_IsNeverChangedOrDeleted_AndTheAnswerSaysHowToCorrectIt()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var issued = await InvoicingCreditToolContext.IssueInvoiceAsync(harness);

        // Act
        var changed = await _context.InvokeAsync(harness, new UpdateDraftInvoiceTool(), new() { ["invoice"] = issued.Number, ["notes"] = "Late" });
        var deleted = await _context.InvokeAsync(harness, new DeleteDraftInvoiceTool(), new() { ["invoice"] = issued.Number });

        // Assert
        Assert.StartsWith($"Nothing was changed: invoice {issued.Number} was issued, and an issued invoice never changes. Replace it with reviseInvoice, or take an amount off with previewCreditNote", changed, StringComparison.Ordinal);
        Assert.StartsWith($"Nothing was deleted: invoice {issued.Number} is open, and only a draft is deleted.", deleted, StringComparison.Ordinal);

        var invoice = await harness.FindInvoiceAsync(issued.ItemId);

        Assert.Equal((InvoiceStatus.Open, null), (invoice.Status, invoice.Notes));
    }

    [Fact]
    public void AnInvoiceThatTookOverAnOrdersDebt_IsOnlyCorrectedWithACreditNote()
    {
        // Arrange
        var invoice = new Invoice { Number = "INV-9", Status = InvoiceStatus.Open, SourceType = "Order" };

        // Act and assert: the sentence never names a tool that would refuse the invoice.
        Assert.DoesNotContain("reviseInvoice", InvoiceToolCorrections.Describe(invoice), StringComparison.Ordinal);
        Assert.Contains("issueCreditNote", InvoiceToolCorrections.Describe(invoice), StringComparison.Ordinal);
        Assert.Contains("waiting for approval", InvoiceToolCorrections.Describe(new Invoice { Status = InvoiceStatus.PendingApproval }), StringComparison.Ordinal);
        Assert.Contains("draftInvoice", InvoiceToolCorrections.Describe(new Invoice { Number = "INV-8", Status = InvoiceStatus.Void }), StringComparison.Ordinal);
    }

    [Fact]
    public async Task DeletingADraft_RemovesIt()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var draft = await harness.CreateDraftAsync();

        // Act
        var answer = await InvokeAsync(harness, new DeleteDraftInvoiceTool(), new() { ["invoice"] = draft.ItemId });

        // Assert
        Assert.True(answer.GetProperty("deleted").GetBoolean());
        Assert.Null(await harness.FindInvoiceAsync(draft.ItemId));
    }

    [Fact]
    public async Task ARevision_ReplacesTheInvoice_OnceItIsIssued()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var issued = await InvoicingCreditToolContext.IssueInvoiceAsync(harness);

        // Act
        var revised = await InvokeAsync(harness, new ReviseInvoiceTool(), new() { ["invoice"] = issued.Number });
        var revisionId = revised.GetProperty("id").GetString();
        var statusUntilThen = (await harness.FindInvoiceAsync(issued.ItemId)).Status;
        await InvokeAsync(harness, new UpdateDraftInvoiceTool(), new() { ["invoice"] = revisionId, ["lines"] = Json("""[{ "description": "Consulting", "unitPrice": 80 }]""") });
        var result = await harness.RunAsync(commands => commands.IssueAsync(revisionId, TestContext.Current.CancellationToken));
        var twice = await _context.InvokeAsync(harness, new ReviseInvoiceTool(), new() { ["invoice"] = issued.Number });

        // Assert
        Assert.True(result.Succeeded, string.Join(" ", result.Errors));
        Assert.Equal(InvoiceStatus.Open, statusUntilThen);
        Assert.Equal(InvoiceStatus.Void, (await harness.FindInvoiceAsync(issued.ItemId)).Status);
        Assert.Equal(80m, (await harness.FindInvoiceAsync(revisionId)).AmountDue);
        Assert.StartsWith("Nothing was drafted: ", twice, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ADeposit_IsAskedFor_AndTakenOffOnceItIsPaid()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var draft = await harness.CreateDraftAsync(invoice => invoice.BillTo.Party = _customer);

        // Act
        var both = await _context.InvokeAsync(harness, new RequestInvoiceDepositTool(), new() { ["invoice"] = draft.ItemId, ["percent"] = 30, ["amount"] = 30 });
        var asked = await InvokeAsync(harness, new RequestInvoiceDepositTool(), new() { ["invoice"] = draft.ItemId, ["percent"] = 30 });
        var depositId = asked.GetProperty("id").GetString();
        var tooSoon = await InvokeAsync(harness, new DeductInvoiceDepositTool(), new() { ["invoice"] = draft.ItemId });

        await InvoicePrepaymentTests.IssueAndPayAsync(harness, depositId, 30m);

        var deducted = await InvokeAsync(harness, new DeductInvoiceDepositTool(), new() { ["invoice"] = draft.ItemId });

        // Assert
        Assert.Equal("Nothing was drafted: give either percent or amount, as a number.", both);
        Assert.Equal((30m, "draft"), (asked.GetProperty("total").GetDecimal(), asked.GetProperty("status").GetString()));
        Assert.False(tooSoon.GetProperty("deducted").GetBoolean());
        Assert.Equal((true, 70m), (deducted.GetProperty("deducted").GetBoolean(), deducted.GetProperty("total").GetDecimal()));
    }

    [Fact]
    public async Task AnotherCustomer_IsNotBilledWhatBelongsToTheOneBefore()
    {
        // Arrange: a paid deposit was taken off one draft; the other only has the customer's order number and saved card.
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var draft = await harness.CreateDraftAsync(invoice => invoice.BillTo.Party = _customer);
        var plain = await harness.CreateDraftAsync(invoice => (invoice.BillTo.Party, invoice.PurchaseOrderNumber, invoice.AutoCharge) = (_customer, "PO-9", true));
        var asked = await InvokeAsync(harness, new RequestInvoiceDepositTool(), new() { ["invoice"] = draft.ItemId, ["percent"] = 30 });

        await InvoicePrepaymentTests.IssueAndPayAsync(harness, asked.GetProperty("id").GetString(), 30m);
        await InvokeAsync(harness, new DeductInvoiceDepositTool(), new() { ["invoice"] = draft.ItemId });

        // Act
        var refused = await _context.InvokeAsync(harness, new UpdateDraftInvoiceTool(), new() { ["invoice"] = draft.ItemId, ["customer"] = "User:other" });
        var changed = await InvokeAsync(harness, new UpdateDraftInvoiceTool(), new() { ["invoice"] = plain.ItemId, ["customer"] = "User:other", ["customerName"] = "Contoso" });

        // Assert
        Assert.StartsWith("Nothing was changed: the draft bills time or charges of the customer it was for, or takes off a deposit they paid.", refused, StringComparison.Ordinal);
        Assert.Equal(_customer, (await harness.FindInvoiceAsync(draft.ItemId)).BillTo.Party);
        Assert.Contains("It no longer charges a saved payment method by itself.", changed.GetProperty("message").GetString(), StringComparison.Ordinal);

        var invoice = await harness.FindInvoiceAsync(plain.ItemId);

        Assert.Equal(("other", null, false), (invoice.BillTo.Party.Id, invoice.PurchaseOrderNumber, invoice.AutoCharge));
    }

    [Theory]
    [InlineData("net 30", "net-30", null)]
    [InlineData("net-30", "net-30", null)]
    [InlineData("Net 45", null, "Nothing was changed: no payment term is 'Net 45'. The store has: Net 30.")]
    public async Task APaymentTerm_IsFoundByItsNameOrId(string given, string expected, string error)
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var draft = await harness.CreateDraftAsync();
        var terms = Mock.Of<IPaymentTermManager>(manager => manager.GetEnabledAsync(It.IsAny<CancellationToken>()) == Task.FromResult<IReadOnlyList<PaymentTerm>>(new[] { new PaymentTerm { ItemId = "net-30", Name = "Net 30" } }));

        // Act
        var answer = await _context.InvokeAsync(harness, new UpdateDraftInvoiceTool(), new() { ["invoice"] = draft.ItemId, ["paymentTermId"] = given }, services: new Dictionary<Type, object> { [typeof(IPaymentTermManager)] = terms });

        // Assert
        Assert.Equal(expected, (await harness.FindInvoiceAsync(draft.ItemId)).PaymentTermId);
        Assert.Equal(error is null, answer.StartsWith('{'));
        Assert.Equal(error ?? answer, answer);
    }

    [Fact]
    public async Task ALateFee_IsThePolicysAmount_AndSaysWhenNoneIsDue()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var issued = await InvoicingCreditToolContext.IssueInvoiceAsync(harness);
        var fees = new Mock<ILateFeeService>();
        var charged = new LateFeeResult();
        var refused = new LateFeeResult();

        refused.DebitNotes.Add(new Invoice { ItemId = "note-2", Status = InvoiceStatus.Draft, Currency = "USD", Totals = new DocumentTotals { Total = 5m } });
        refused.Errors.Add("The books are closed.");

        charged.DebitNotes.Add(new Invoice { ItemId = "note-1", Status = InvoiceStatus.Open, Number = "DN-1", Currency = "USD", Totals = new DocumentTotals { Total = 5m } });
        fees.SetupSequence(service => service.AssessAsync(issued.ItemId, DateOnly.FromDateTime(InvoicingTestHarness.Now), It.IsAny<CancellationToken>()))
            .ReturnsAsync(charged)
            .ReturnsAsync(new LateFeeResult())
            .ReturnsAsync(refused);

        var services = new Dictionary<Type, object> { [typeof(ILateFeeService)] = fees.Object };

        // Act
        var first = Json(await _context.InvokeAsync(harness, new AssessLateFeeTool(), new() { ["invoice"] = issued.Number }, services: services));
        var second = Json(await _context.InvokeAsync(harness, new AssessLateFeeTool(), new() { ["invoice"] = issued.Number }, services: services));
        var notIssued = Json(await _context.InvokeAsync(harness, new AssessLateFeeTool(), new() { ["invoice"] = issued.Number }, services: services));

        // Assert
        Assert.Equal((true, "DN-1", 5m), (first.GetProperty("charged").GetBoolean(), first.GetProperty("debitNotes")[0].GetProperty("number").GetString(), first.GetProperty("debitNotes")[0].GetProperty("total").GetDecimal()));
        Assert.Equal((false, $"No late fee is due on invoice {issued.Number} now, so nothing was charged."), (second.GetProperty("charged").GetBoolean(), second.GetProperty("message").GetString()));
        Assert.Equal((false, "note-2"), (notIssued.GetProperty("charged").GetBoolean(), Assert.Single(notIssued.GetProperty("notIssued").EnumerateArray()).GetProperty("id").GetString()));
        Assert.StartsWith("No late fee was charged; read the errors. A fee was drafted but not issued", notIssued.GetProperty("message").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ACustomersStatement_IsRead_AndNotSent()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var statements = new Mock<IInvoiceStatementService>();
        var statement = new InvoiceStatement
        {
            Currency = "USD",
            OpeningBalance = 20m,
            ClosingBalance = 100m,
            Recipient = new DocumentParty { Party = _customer, Contact = new ContactInfo { Name = "Fabrikam Ltd." } },
        };

        statements.Setup(service => service.BuildAsync(It.Is<InvoiceStatementRequest>(request => request.Party == _customer && request.Kind == InvoiceStatementKind.Activity && request.From == new DateOnly(2026, 11, 1)), It.IsAny<CancellationToken>())).ReturnsAsync(statement);

        // Act
        var answer = Json(await _context.InvokeAsync(harness, new GetCustomerStatementTool(), new() { ["customer"] = _customer.ToString(), ["kind"] = "activity" }, services: new Dictionary<Type, object> { [typeof(IInvoiceStatementService)] = statements.Object }));

        // Assert
        Assert.Equal((20m, 100m, "2026-11-13"), (answer.GetProperty("openingBalance").GetDecimal(), answer.GetProperty("closingBalance").GetDecimal(), answer.GetProperty("to").GetString()));
        statements.Verify(service => service.SendAsync(It.IsAny<InvoiceStatement>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private async Task<JsonElement> InvokeAsync(InvoicingTestHarness harness, AIFunction tool, Dictionary<string, object> values)
    {
        var answer = await _context.InvokeAsync(harness, tool, values);

        Assert.True(answer.StartsWith('{'), answer);

        return Json(answer);
    }

    private static JsonElement Json(string text)
        => JsonSerializer.Deserialize<JsonElement>(text);
}
