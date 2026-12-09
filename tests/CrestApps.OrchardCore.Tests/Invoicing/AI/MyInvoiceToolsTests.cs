using System.Text.Json;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Invoicing.AI;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Parties.Models;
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

    private static async Task<Invoice> IssueAsync(InvoicingTestHarness harness, string userId)
    {
        var draft = await harness.CreateDraftAsync(invoice => invoice.BillTo.Party = new PartyRef(PartyKinds.User, userId));
        var issued = await harness.RunAsync(commands => commands.IssueAsync(draft.ItemId, TestContext.Current.CancellationToken));

        Assert.True(issued.Succeeded, string.Join(" ", issued.Errors));

        return issued.Invoice;
    }
}
