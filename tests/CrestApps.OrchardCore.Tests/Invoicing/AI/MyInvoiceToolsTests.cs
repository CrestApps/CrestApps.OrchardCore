using System.Text.Json;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Invoicing.AI;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Transactions;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace CrestApps.OrchardCore.Tests.Invoicing.AI;

/// <summary>
/// The customer's own invoice tools act only for the signed-in person (user-1 in the context): they list and read that
/// person's invoices, answer another person's invoice as not found, and start paying only what that person owes.
/// </summary>
public sealed class MyInvoiceToolsTests
{
    private readonly InvoicingCreditToolContext _context = new();

    [Fact]
    public async Task ListMyInvoices_ListsOnlyTheCallersInvoices_AndRefusesNobody()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var mine = await IssueAsync(harness, "user-1");
        var theirs = await IssueAsync(harness, "user-2");

        // Act
        var nobody = await _context.InvokeAsync(harness, new ListMyInvoicesTool(), [], signedIn: false);
        var answer = await _context.InvokeAsync(harness, new ListMyInvoicesTool(), []);

        // Assert
        var listed = JsonElement.Parse(answer).GetProperty("invoices").EnumerateArray().Select(invoice => invoice.GetProperty("id").GetString()).ToList();

        Assert.Contains("not allowed", nobody, StringComparison.Ordinal);
        Assert.Contains(mine.ItemId, listed);
        Assert.DoesNotContain(theirs.ItemId, listed);
    }

    [Fact]
    public async Task ListMyInvoices_UnpaidOnly_FindsWhatIsOwedBehindAPageOfPaidInvoices()
    {
        // Arrange: a page of newer paid invoices, then a voided, an unpaid and a partly paid one, each older.
        await using var harness = await InvoicingTestHarness.CreateAsync();

        for (var index = 0; index < 25; index++)
        {
            await IssueAsync(harness, "user-1", invoice => invoice.Lines[0].UnitPrice = 0m);
        }

        var voided = await IssueAsync(harness, "user-1", invoice => invoice.CreatedUtc = InvoicingTestHarness.Now.AddDays(-1));
        var unpaid = await IssueAsync(harness, "user-1", invoice => invoice.CreatedUtc = InvoicingTestHarness.Now.AddDays(-2));
        var partlyPaid = await IssueAsync(harness, "user-1", invoice => invoice.CreatedUtc = InvoicingTestHarness.Now.AddDays(-3));

        await harness.RunAsync(commands => commands.VoidAsync(voided.ItemId, "Duplicate", TestContext.Current.CancellationToken));
        await harness.OnLedgerAsync(ledger => ledger.RecordPaymentAsync(partlyPaid.TransactionId, new TransactionPaymentRequest { Amount = 40m }, TestContext.Current.CancellationToken));

        // Act
        var answer = JsonElement.Parse(await _context.InvokeAsync(harness, new ListMyInvoicesTool(), new() { ["unpaidOnly"] = true }));

        // Assert
        Assert.Equal([unpaid.ItemId, partlyPaid.ItemId], ReadIds(answer));
        Assert.Equal([100m, 60m], answer.GetProperty("invoices").EnumerateArray().Select(invoice => invoice.GetProperty("amountDue").GetDecimal()));
        Assert.Equal(2, answer.GetProperty("total").GetInt32());
        Assert.False(answer.TryGetProperty("more", out _));
    }

    [Fact]
    public async Task ListMyInvoices_UnpaidOnly_PagesThroughUnpaidAndPartlyPaidTogether()
    {
        // Arrange: 27 open invoices, each a day older than the one before; every third is partly paid.
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var expected = new List<string>();

        for (var index = 0; index < 27; index++)
        {
            var created = InvoicingTestHarness.Now.AddDays(-index);
            var issued = await IssueAsync(harness, "user-1", invoice => invoice.CreatedUtc = created);

            expected.Add(issued.ItemId);

            if (index % 3 == 0)
            {
                await harness.OnLedgerAsync(ledger => ledger.RecordPaymentAsync(issued.TransactionId, new TransactionPaymentRequest { Amount = 40m }, TestContext.Current.CancellationToken));
            }
        }

        // Act
        var first = JsonElement.Parse(await _context.InvokeAsync(harness, new ListMyInvoicesTool(), new() { ["unpaidOnly"] = true }));
        var second = JsonElement.Parse(await _context.InvokeAsync(harness, new ListMyInvoicesTool(), new() { ["unpaidOnly"] = true, ["page"] = 2 }));

        // Assert
        Assert.Equal(expected.Take(25), ReadIds(first));
        Assert.Equal(expected.Skip(25), ReadIds(second));
        Assert.Equal((27, 27), (first.GetProperty("total").GetInt32(), second.GetProperty("total").GetInt32()));
        Assert.True(first.GetProperty("more").GetBoolean());
        Assert.False(second.TryGetProperty("more", out _));
    }

    [Fact]
    public async Task GetMyInvoice_ReadsTheCallersInvoice_AndAnswersAnotherAsNotFound()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var mine = await IssueAsync(harness, "user-1");
        var theirs = await IssueAsync(harness, "user-2");

        // Act
        var read = await _context.InvokeAsync(harness, new GetMyInvoiceTool(), new() { ["invoice"] = mine.Number });
        var other = await _context.InvokeAsync(harness, new GetMyInvoiceTool(), new() { ["invoice"] = theirs.Number });

        // Assert
        Assert.Equal(100m, JsonElement.Parse(read).GetProperty("invoice").GetProperty("amountDue").GetDecimal());
        Assert.Equal("You have no invoice with that number or id. List yours with listMyInvoices.", other);
    }

    [Fact]
    public async Task PayMyInvoices_LeavesOutAnotherPersonsInvoice_AndSaysWhenPayingOnlineIsOff()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var mine = await IssueAsync(harness, "user-1");
        var theirs = await IssueAsync(harness, "user-2");

        // Act
        var onlyTheirs = await _context.InvokeAsync(harness, new PayMyInvoicesTool(), new() { ["invoices"] = new[] { theirs.ItemId } });
        var mineToo = await _context.InvokeAsync(harness, new PayMyInvoicesTool(), new() { ["invoices"] = new[] { mine.ItemId, theirs.ItemId } });

        // Assert
        Assert.StartsWith("Nothing was started: none of those is an invoice of yours", onlyTheirs);
        Assert.Equal("Nothing was started: paying online is not available on this site. Contact the business to pay.", mineToo);
    }

    [Fact]
    public async Task PayMyInvoices_StartsOneCheckout_ForTheCallersOpenInvoice()
    {
        // Arrange
        var engine = new Mock<ICheckoutEngine>();
        StartCheckoutRequest started = null;
        engine
            .Setup(checkout => checkout.StartAsync(It.IsAny<StartCheckoutRequest>(), It.IsAny<CancellationToken>()))
            .Callback((StartCheckoutRequest request, CancellationToken _) => started = request)
            .ReturnsAsync(new CheckoutSession { SessionId = "session-1", CurrentStep = "payment" });

        await using var harness = await InvoicingTestHarness.CreateAsync(configureServices: services => services.AddSingleton(engine.Object));
        var mine = await IssueAsync(harness, "user-1");

        // Act
        var answer = await _context.InvokeAsync(harness, new PayMyInvoicesTool(), new() { ["invoices"] = new[] { mine.Number } });

        // Assert: the checkout pays the invoice's transaction; without a request no link can be built, and the answer says so.
        Assert.NotNull(started);
        Assert.Equal(mine.TransactionId, started.ReferenceId);
        Assert.Equal("The payment could not be given a link here. Pay the invoices from My invoices on the site.", answer);
    }

    private static IEnumerable<string> ReadIds(JsonElement answer)
        => answer.GetProperty("invoices").EnumerateArray().Select(invoice => invoice.GetProperty("id").GetString());

    private static async Task<Invoice> IssueAsync(InvoicingTestHarness harness, string userId, Action<Invoice> configure = null)
    {
        var draft = await harness.CreateDraftAsync(invoice =>
        {
            invoice.BillTo.Party = new PartyRef(PartyKinds.User, userId);
            configure?.Invoke(invoice);
        });
        var issued = await harness.RunAsync(commands => commands.IssueAsync(draft.ItemId, TestContext.Current.CancellationToken));

        Assert.True(issued.Succeeded, string.Join(" ", issued.Errors));

        return issued.Invoice;
    }
}
