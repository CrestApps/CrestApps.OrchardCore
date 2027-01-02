using CrestApps.OrchardCore.Customers.Services;
using CrestApps.OrchardCore.Invoicing.AI;
using CrestApps.OrchardCore.Invoicing.AI.Batches;
using CrestApps.OrchardCore.Invoicing.AI.Calls;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace CrestApps.OrchardCore.Tests.Invoicing.AI;

/// <summary>
/// The assistant keeps to the same pauses as the site's own reminders, holds a reminder that the customer's credit covers,
/// says why, and sends it all the same only when it is told to.
/// </summary>
public sealed class ReminderHoldTests
{
    private static readonly PartyRef _customer = new(PartyKinds.User, "user-77");

    private readonly InvoicingLifecycleToolContext _context = new();

    [Fact]
    public async Task ACustomerWithPausedReminders_GetsNone_UntilItIsAskedForAllTheSame()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var invoice = await IssueAsync(harness, new DateOnly(2026, 10, 1));
        var services = Paused(_customer);

        // Act
        var held = await InvokeAsync(harness, new SendInvoiceReminderTool(), services, new() { ["invoice"] = invoice.Number });
        var heldCard = await InvokeAsync(harness, Card(), services, new() { ["invoice"] = invoice.Number });
        var heldEmails = harness.Emails.Count;
        var card = await InvokeAsync(harness, Card(), services, new() { ["invoice"] = invoice.Number, ["sendAnyway"] = true });
        var sent = await InvokeAsync(harness, new SendInvoiceReminderTool(), services, new() { ["invoice"] = invoice.Number, ["sendAnyway"] = true });

        // Assert
        Assert.StartsWith($"Nothing was sent for invoice {invoice.Number}: the reminders of this customer are paused.", held, StringComparison.Ordinal);
        Assert.Equal($"This will be refused: reminders of invoice {invoice.Number} are paused, or a credit covers it.", heldCard);
        Assert.Equal(0, heldEmails);
        Assert.EndsWith("although reminders are paused or a credit covers it.", card, StringComparison.Ordinal);
        Assert.Contains("A reminder of invoice ", sent, StringComparison.Ordinal);
        Assert.Single(harness.Emails);
    }

    [Fact]
    public async Task AList_LeavesOutWhatIsHeld_AndWhatWasPausedAfterItWasShown()
    {
        // Arrange
        var paused = new List<PartyRef>();
        var settings = Paused(paused);
        await using var harness = await InvoicingTestHarness.CreateAsync(configureServices: services => services.AddSingleton((IPartyCollectionSettingsService)settings[typeof(IPartyCollectionSettingsService)]));
        var invoice = await IssueAsync(harness, new DateOnly(2026, 10, 1));
        var other = await InvoicingLifecycleToolContext.IssueInvoiceAsync(harness, draft =>
        {
            draft.DueDate = new DateOnly(2026, 10, 1);
            draft.InternalNote = "In dispute.";
        });

        // Act
        var before = InvoicingLifecycleToolContext.Parse(await InvokeAsync(harness, new PrepareInvoiceBatchTool(), settings, new() { ["action"] = "remind" }));

        paused.Add(_customer);

        var after = InvoicingLifecycleToolContext.Parse(await InvokeAsync(harness, new PrepareInvoiceBatchTool(), settings, new() { ["action"] = "remind" }));
        var sent = InvoicingLifecycleToolContext.Parse(await InvokeAsync(harness, new SendInvoiceReminderTool(), settings, new() { ["previewToken"] = before.GetProperty("previewToken").GetString() }));

        // Assert
        Assert.Equal(2, before.GetProperty("count").GetInt32());
        Assert.True(after.TryGetProperty("invoices", out _), after.GetRawText());

        var line = Assert.Single(after.GetProperty("invoices").EnumerateArray());

        Assert.Equal((other.Number, "In dispute."), (line.GetProperty("invoice").GetString(), line.GetProperty("staffNote").GetString()));
        Assert.True(line.GetProperty("daysLate").GetInt32() > 0);
        Assert.Equal("the reminders of this customer are paused", Assert.Single(after.GetProperty("leftOut").EnumerateArray()).GetProperty("why").GetString());
        Assert.Equal((1, invoice.Number), (sent.GetProperty("done").GetInt32(), Assert.Single(sent.GetProperty("leftOut").EnumerateArray()).GetProperty("invoice").GetString()));
    }

    [Fact]
    public async Task ACreditThatCoversTheInvoice_HoldsTheReminder_AndGetInvoiceSaysSo()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var invoice = await IssueAsync(harness, new DateOnly(2026, 10, 1));
        var credit = new Mock<ICustomerCreditService>();

        credit.Setup(service => service.CanHold(_customer)).Returns(true);
        credit.Setup(service => service.GetBalanceAsync(_customer, invoice.Currency, It.IsAny<CancellationToken>())).ReturnsAsync(invoice.AmountDue);

        var services = Paused();

        services[typeof(ICustomerCreditService)] = credit.Object;

        // Act
        var held = await InvokeAsync(harness, new SendInvoiceReminderTool(), services, new() { ["invoice"] = invoice.Number });
        var read = InvoicingLifecycleToolContext.Parse(await InvokeAsync(harness, new GetInvoiceTool(), services, new() { ["invoice"] = invoice.Number }));

        // Assert
        Assert.Contains("the customer has a credit of $100.00 USD, which covers it", held, StringComparison.Ordinal);
        Assert.Equal(100m, read.GetProperty("customerCredit").GetDecimal());
        Assert.StartsWith("the customer has a credit", read.GetProperty("noReminderBecause").GetString(), StringComparison.Ordinal);
        Assert.Empty(harness.Emails);
    }

    [Fact]
    public async Task OnlyInvoicesLateEnough_AreFoundAndListed()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var late = await IssueAsync(harness, new DateOnly(2026, 1, 1));
        var found = InvoicingLifecycleToolContext.Parse(await InvokeAsync(harness, new PrepareInvoiceBatchTool(), Paused(), new() { ["action"] = "remind" }));
        var days = Assert.Single(found.GetProperty("invoices").EnumerateArray()).GetProperty("daysLate").GetInt32();

        // Act
        var exactly = InvoicingLifecycleToolContext.Parse(await InvokeAsync(harness, new FindInvoicesTool(), Paused(), new() { ["minDaysLate"] = days }));
        var later = InvoicingLifecycleToolContext.Parse(await InvokeAsync(harness, new FindInvoicesTool(), Paused(), new() { ["minDaysLate"] = days + 1 }));
        var listed = await InvokeAsync(harness, new PrepareInvoiceBatchTool(), Paused(), new() { ["action"] = "remind", ["minDaysLate"] = days + 1 });
        var unknown = await InvokeAsync(harness, new FindInvoicesTool(), Paused(), new() { ["customer"] = "Fabrikam" });
        var paid = await InvokeAsync(harness, new FindInvoicesTool(), Paused(), new() { ["status"] = "paid", ["minDaysLate"] = 1 });

        // Assert
        Assert.Equal(late.Number, Assert.Single(exactly.GetProperty("invoices").EnumerateArray()).GetProperty("number").GetString());
        Assert.Equal(0, later.GetProperty("count").GetInt32());
        Assert.DoesNotContain(late.Number, listed, StringComparison.Ordinal);
        Assert.Equal("Nothing was read: 'customer' is not an argument of findInvoices. Use only the arguments the tool declares.", unknown);
        Assert.StartsWith("Nothing was read: only an open invoice is late", paid, StringComparison.Ordinal);
    }

    private static ToolCallSentence<InvoiceCallDescriber> Card()
        => new(SendInvoiceReminderTool.ToolName);

    private static Task<Invoice> IssueAsync(InvoicingTestHarness harness, DateOnly dueDate)
        => InvoicingLifecycleToolContext.IssueInvoiceAsync(harness, draft =>
        {
            draft.DueDate = dueDate;
            draft.BillTo.Party = _customer;
        });

    private static Dictionary<Type, object> Paused(params List<PartyRef> parties)
    {
        var service = new Mock<IPartyCollectionSettingsService>();

        service.Setup(item => item.GetAsync(It.IsAny<PartyRef>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((PartyRef party, CancellationToken _) => parties.Contains(party) ? new PartyCollectionSettings { Party = party, RemindersPaused = true } : null);
        service.Setup(item => item.GetExclusionsAsync(It.IsAny<CancellationToken>())).ReturnsAsync(() => new PartyCollectionExclusions(parties.Select(party => new PartyCollectionSettings { Party = party, RemindersPaused = true })));

        return new() { [typeof(IPartyCollectionSettingsService)] = service.Object };
    }

    private Task<string> InvokeAsync(InvoicingTestHarness harness, Microsoft.Extensions.AI.AIFunction tool, Dictionary<Type, object> services, Dictionary<string, object> values)
        => _context.InvokeAsync(harness, tool, values, services: services);
}
