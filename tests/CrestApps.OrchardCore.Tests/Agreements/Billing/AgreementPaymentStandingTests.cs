using System.Security.Claims;
using CrestApps.Core;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Invoicing.Services;
using CrestApps.OrchardCore.Agreements.Invoicing.Workflows;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;
using static CrestApps.OrchardCore.Tests.Agreements.Billing.AgreementBillingKit;

namespace CrestApps.OrchardCore.Tests.Agreements.Billing;

/// <summary>
/// Whether an agreement that is no longer overdue was really paid, that a payment returned long after it cleared makes it
/// overdue again, and what a workflow is told when it asks how the payments of an agreement stand.
/// </summary>
public sealed class AgreementPaymentStandingTests
{
    // Only money lets a customer back in: an invoice that is voided, written off or revised isn't overdue either.
    [Theory]
    [InlineData("pay", false)]
    [InlineData("void", true)]
    [InlineData("write off", true)]
    [InlineData("pay a little, then write off", true)]
    [InlineData("revise", true)]
    public async Task WhatEndsAnOverdueInvoice_IsKept(string how, bool endedUnpaid)
    {
        // Arrange (due on issue)
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        var invoice = Assert.Single(await kit.InvoicesAsync());
        kit.Now = kit.Now.AddDays(3);
        await kit.SyncDueAsync();

        // Act
        switch (how)
        {
            case "pay":
                await PayAsync(kit, invoice.TransactionId, invoice.AmountDue);
                break;
            case "void":
                await RunAsync(kit, commands => commands.VoidAsync(invoice.ItemId, "A mistake", TestContext.Current.CancellationToken));
                break;
            case "revise":
                await RunAsync(kit, commands => commands.ReviseAsync(invoice.ItemId, TestContext.Current.CancellationToken));
                await RunAsync(kit, async commands => await commands.IssueAsync((await kit.InvoicesAsync()).Single(item => item.RevisionOfId == invoice.ItemId).ItemId, TestContext.Current.CancellationToken));
                break;
            default:
                if (how != "write off")
                {
                    await PayAsync(kit, invoice.TransactionId, 1m);
                    await kit.SyncDueAsync();
                }

                await RunAsync(kit, commands => commands.WriteOffAsync(invoice.ItemId, "They closed", TestContext.Current.CancellationToken));
                break;
        }

        await kit.SyncDueAsync();

        // Assert
        var record = await kit.FindAsync(agreement.ItemId);
        Assert.Equal(["Overdue", "Current"], kit.Told.Where(told => told is "Overdue" or "Current"));
        Assert.Equal((null, endedUnpaid), (record.OverdueSinceUtc, record.OverdueEndedUnpaid));
    }

    [Fact]
    public async Task OneOfTwoOverdueInvoicesVoided_AndTheOtherPaid_WasNotAllPaid_AndTheNextTimeStartsAfresh()
    {
        // Arrange (due on issue; the second is the next month's)
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        kit.Now = new DateTime(2026, 12, 3, 12, 0, 0, DateTimeKind.Utc);
        await kit.SyncDueAsync();
        kit.Now = kit.Now.AddDays(3);
        await kit.SyncDueAsync();
        var invoices = await kit.InvoicesAsync();
        Assert.Equal(2, invoices.Count);

        // Act
        await RunAsync(kit, commands => commands.VoidAsync(invoices[0].ItemId, "A mistake", TestContext.Current.CancellationToken));
        await kit.SyncDueAsync();
        await PayAsync(kit, invoices[1].TransactionId, invoices[1].AmountDue);
        await kit.SyncDueAsync();
        var first = await kit.FindAsync(agreement.ItemId);

        kit.Now = new DateTime(2027, 1, 5, 12, 0, 0, DateTimeKind.Utc);
        await kit.SyncDueAsync();
        kit.Now = kit.Now.AddDays(3);
        await kit.SyncDueAsync();
        var last = (await kit.InvoicesAsync())[^1];
        await PayAsync(kit, last.TransactionId, last.AmountDue);
        await kit.SyncDueAsync();
        var second = await kit.FindAsync(agreement.ItemId);

        // Assert
        Assert.Equal(["Overdue", "Current", "Overdue", "Current"], kit.Told.Where(told => told is "Overdue" or "Current"));
        Assert.Equal((true, false), (first.OverdueEndedUnpaid, second.OverdueEndedUnpaid));
    }

    // The revision asks for the same money and is overdue itself, so the agreement was never paid up in between.
    [Fact]
    public async Task ARevisionThatIsOverdueItself_KeepsTheAgreementOverdue()
    {
        // Arrange (due on issue)
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        var invoice = Assert.Single(await kit.InvoicesAsync());
        kit.Now = kit.Now.AddDays(3);
        await kit.SyncDueAsync();
        var since = (await kit.FindAsync(agreement.ItemId)).OverdueSinceUtc;
        await RunAsync(kit, commands => commands.ReviseAsync(invoice.ItemId, TestContext.Current.CancellationToken));
        var revision = (await kit.InvoicesAsync()).Single(item => item.RevisionOfId == invoice.ItemId);
        await RunAsync(kit, commands => commands.IssueAsync(revision.ItemId, TestContext.Current.CancellationToken));

        // Act: nobody looks until days later.
        kit.Now = kit.Now.AddDays(3);
        await kit.SyncDueAsync();
        var record = await kit.FindAsync(agreement.ItemId);
        revision = await kit.Harness.FindInvoiceAsync(revision.ItemId);
        await PayAsync(kit, revision.TransactionId, revision.AmountDue);
        await kit.SyncDueAsync();

        // Assert
        Assert.NotNull(since);
        Assert.Equal((since, false), (record.OverdueSinceUtc, record.OverdueEndedUnpaid));
        Assert.Equal(["Overdue", "Current"], kit.Told.Where(told => told is "Overdue" or "Current"));
        Assert.False((await kit.FindAsync(agreement.ItemId)).OverdueEndedUnpaid);
    }

    // A bank may return a debit two months after it cleared.
    [Fact]
    public async Task APaymentReturnedAfterItCleared_MakesTheAgreementOverdueAgain_UntilItIsPaid()
    {
        // Arrange (due on issue, and paid)
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item =>
        {
            item.EndDate = new DateOnly(2026, 11, 30);
            item.Additions = [Line()];
        });
        var invoice = Assert.Single(await kit.InvoicesAsync());
        var paid = await PayAsync(kit, invoice.TransactionId, invoice.AmountDue);
        await kit.SyncDueAsync();
        Assert.True(Assert.Single((await kit.FindAsync(agreement.ItemId)).Invoices).IsClosed);
        kit.Now = kit.Now.AddDays(3);

        // Act
        var returned = await kit.Harness.OnLedgerAsync(ledger => ledger.ReverseAsync(invoice.TransactionId, paid.Event.Id, "R10", TestContext.Current.CancellationToken));
        await kit.SyncDueAsync();
        await kit.SyncDueAsync();
        var whileReturned = await kit.FindAsync(agreement.ItemId);
        await PayAsync(kit, invoice.TransactionId, invoice.AmountDue);
        await kit.SyncDueAsync();

        // Assert
        Assert.True(returned.Succeeded, string.Join(" ", returned.Errors));
        Assert.NotNull(whileReturned.OverdueSinceUtc);
        Assert.Equal(["Overdue", "Current"], kit.Told.Where(told => told is "Overdue" or "Current"));
        var record = await kit.FindAsync(agreement.ItemId);
        Assert.Equal((null, false), (record.OverdueSinceUtc, record.OverdueEndedUnpaid));
    }

    // The bank just took the money back, so charging the same method again is for a person to decide.
    [Theory]
    [InlineData("charged")]
    [InlineData("scheduled")]
    [InlineData("held")]
    [InlineData("stopped")]
    [InlineData("awaiting")]
    public async Task AnInvoiceWhosePaymentIsReturned_IsOverdueAgain_AndNeverChargedByItself(string how)
    {
        // Arrange (due on issue, or in ten days)
        await using var kit = await CreateAsync(
            new AgreementBillingSettings { DefaultCollectionMode = AgreementCollectionMode.AutoPay, PaymentTermId = how == "charged" ? null : "ten-days" },
            how == "charged" ? null : DueInTenDays);
        kit.SetCard(how != "awaiting");
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        var invoice = Assert.Single(await kit.InvoicesAsync());

        switch (how)
        {
            case "held":
                await kit.ApplyAsync(agreement.ItemId, AgreementAction.Suspend);
                await kit.SyncAsync(agreement.ItemId);
                break;
            case "stopped":
                await kit.CollectAsync(agreement.ItemId, AgreementCollectionMode.Manual);
                break;
        }

        if (how == "charged")
        {
            // As when it is charged before billing sees it.
            await ChangeEntryAsync(kit, agreement.ItemId, entry => entry.ChargeState = AgreementInvoiceChargeState.None);
        }

        var before = Assert.Single((await kit.FindAsync(agreement.ItemId)).Invoices).ChargeState;

        if (how != "charged")
        {
            await PayAsync(kit, invoice.TransactionId, invoice.AmountDue);
        }

        await kit.SyncAsync(agreement.ItemId);
        Assert.True(Assert.Single((await kit.FindAsync(agreement.ItemId)).Invoices).IsClosed);

        switch (how)
        {
            case "held":
                await kit.ApplyAsync(agreement.ItemId, AgreementAction.Resume);
                await kit.SyncAsync(agreement.ItemId);
                break;
            case "stopped":
                await kit.CollectAsync(agreement.ItemId, AgreementCollectionMode.AutoPay);
                break;
            case "awaiting":
                kit.SetCard(true);
                break;
        }

        var charged = kit.Harness.ChargedCards.Count;

        // Act
        await ReturnAsync(kit, invoice.TransactionId);
        await kit.SyncAsync(agreement.ItemId);
        await kit.ChargeDueAsync();
        kit.Now = kit.Now.AddDays(12);
        await kit.ChargeDueAsync();
        await kit.SyncDueAsync();
        await kit.SyncDueAsync();
        await kit.ChargeDueAsync();

        // Assert
        var record = await kit.FindAsync(agreement.ItemId);
        var entry = record.Invoices.Single(item => item.InvoiceId == invoice.ItemId);
        Assert.Equal(how switch
        {
            "charged" => AgreementInvoiceChargeState.None,
            "scheduled" => AgreementInvoiceChargeState.Scheduled,
            "held" => AgreementInvoiceChargeState.Held,
            "stopped" => AgreementInvoiceChargeState.Stopped,
            _ => AgreementInvoiceChargeState.Awaiting,
        }, before);
        Assert.Equal(charged, kit.Harness.ChargedCards.Count);
        Assert.NotNull(record.OverdueSinceUtc);
        Assert.Equal((true, false, AgreementInvoiceChargeState.Left), (entry.IsOverdue, entry.IsClosed, entry.ChargeState));

        // A person may have it charged after all.
        var scheduled = await kit.RunAsync(services => services.GetRequiredService<ISavedPaymentMethodChargeService>().ScheduleAsync(invoice.TransactionId, savedPaymentMethodId: null, kit.Now, TestContext.Current.CancellationToken));
        Assert.True(scheduled.Succeeded, string.Join(" ", scheduled.Errors));
        await kit.SyncDueAsync();
        await kit.ChargeDueAsync();
        await kit.SyncDueAsync();
        Assert.Equal(charged + 1, kit.Harness.ChargedCards.Count);
        Assert.Null((await kit.FindAsync(agreement.ItemId)).OverdueSinceUtc);
    }

    // The charge couldn't be taken off as the payment was returned, or nobody looked yet.
    [Fact]
    public async Task AChargeThatIsStillScheduled_WaitsWhenThePaymentWasReturned_UntilItIsTakenOff()
    {
        // Arrange (due in ten days)
        await using var kit = await CreateAsync(new AgreementBillingSettings { DefaultCollectionMode = AgreementCollectionMode.AutoPay, PaymentTermId = "ten-days" }, DueInTenDays);
        kit.SetCard(true);
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        var invoice = Assert.Single(await kit.InvoicesAsync());
        await PayAsync(kit, invoice.TransactionId, invoice.AmountDue);
        await kit.SyncAsync(agreement.ItemId);
        kit.RefuseCancel = true;

        // Act
        await ReturnAsync(kit, invoice.TransactionId);
        kit.Now = kit.Now.AddDays(12);
        await kit.ChargeDueAsync();
        await kit.SyncDueAsync();
        kit.Now = kit.Now.AddHours(2);
        await kit.ChargeDueAsync();
        var isScheduled = await kit.ChargedOnAsync(invoice.TransactionId) is not null;
        kit.RefuseCancel = false;
        await kit.SyncDueAsync();
        kit.Now = kit.Now.AddHours(2);
        await kit.ChargeDueAsync();

        // Assert
        Assert.True(isScheduled);
        Assert.Null(await kit.ChargedOnAsync(invoice.TransactionId));
        Assert.Empty(kit.Harness.ChargedCards);
        Assert.Equal(AgreementInvoiceChargeState.Left, (await kit.FindAsync(agreement.ItemId)).Invoices.Single(item => item.InvoiceId == invoice.ItemId).ChargeState);
    }

    // Found by the first run after an upgrade: nobody was told as the bank took the money back.
    [Fact]
    public async Task APaymentReturnedLongAgo_MakesTheAgreementOverdueOnce_AndNothingIsCharged()
    {
        // Arrange (due on issue, and paid with the card; its return is written down where no handler hears of it)
        await using var kit = await CreateAsync(new AgreementBillingSettings { DefaultCollectionMode = AgreementCollectionMode.AutoPay });
        kit.SetCard(true);
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        var invoice = Assert.Single(await kit.InvoicesAsync());
        await ReturnAsync(kit, invoice.TransactionId);
        await ChangeEntryAsync(kit, agreement.ItemId, entry => (entry.IsClosed, entry.ChargeState) = (true, AgreementInvoiceChargeState.None));
        Assert.Null((await kit.FindAsync(agreement.ItemId)).OverdueSinceUtc);
        kit.Now = kit.Now.AddDays(5);

        // Act
        await kit.SyncDueAsync();
        await kit.ChargeDueAsync();
        await kit.SyncDueAsync();

        // Assert
        Assert.Single(kit.Harness.ChargedCards);
        Assert.Equal(["Overdue"], kit.Told.Where(told => told is "Overdue" or "Current"));
    }

    [Fact]
    public async Task TheRevisionOfAnInvoiceWhosePaymentWasReturned_IsNotCharged()
    {
        // Arrange (due on issue, and paid with the card)
        await using var kit = await CreateAsync(new AgreementBillingSettings { DefaultCollectionMode = AgreementCollectionMode.AutoPay });
        kit.SetCard(true);
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        await kit.SyncAsync(agreement.ItemId);
        var invoice = Assert.Single(await kit.InvoicesAsync());
        await ReturnAsync(kit, invoice.TransactionId);
        await kit.SyncAsync(agreement.ItemId);
        kit.Now = kit.Now.AddDays(3);
        await kit.SyncDueAsync();

        // Act
        await RunAsync(kit, commands => commands.ReviseAsync(invoice.ItemId, TestContext.Current.CancellationToken));
        await kit.SyncDueAsync();
        var revision = (await kit.InvoicesAsync()).Single(item => item.RevisionOfId == invoice.ItemId);
        await RunAsync(kit, commands => commands.IssueAsync(revision.ItemId, TestContext.Current.CancellationToken));
        await kit.SyncDueAsync();
        await kit.ChargeDueAsync();

        // Assert
        Assert.Single(kit.Harness.ChargedCards);
        Assert.Equal((InvoiceStatus.Open, false), ((await kit.Harness.FindInvoiceAsync(revision.ItemId)).Status, revision.AutoCharge));
    }

    // Nothing took a charge off the revision: the invoice it copies has none since its payment was returned. So there is none
    // to put back once the days off are credited, or the agreement is collected automatically again.
    [Theory]
    [InlineData("suspended", false, false)]
    [InlineData("suspended", true, false)]
    [InlineData("suspended", true, true)]
    [InlineData("by hand", false, false)]
    [InlineData("by hand", true, false)]
    public async Task TheRevisionOfAnInvoiceWhosePaymentWasReturned_IsNotCharged_OnceWhatHeldChargesIsOver(string how, bool isIssuedMeanwhile, bool isRevisedTwice)
    {
        // Arrange (300 for November, due on issue, and paid with the card)
        await using var kit = await CreateAsync(new AgreementBillingSettings { DefaultCollectionMode = AgreementCollectionMode.AutoPay });
        kit.SetCard(true);
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        await ReturnAndHoldAsync(kit, agreement.ItemId, how);

        // Act
        var revision = await ReviseAsync(kit, agreement.ItemId, Assert.Single(await kit.InvoicesAsync()).ItemId);

        if (isIssuedMeanwhile)
        {
            await IssueAsync(kit, agreement.ItemId, revision.ItemId);
        }

        if (isRevisedTwice)
        {
            revision = await ReviseAsync(kit, agreement.ItemId, revision.ItemId);
            await IssueAsync(kit, agreement.ItemId, revision.ItemId);
        }

        kit.Now = kit.Now.AddDays(7);
        await EndHoldAsync(kit, agreement.ItemId, how);

        if (!isIssuedMeanwhile)
        {
            await IssueAsync(kit, agreement.ItemId, revision.ItemId);
        }

        await CreditAsync(kit, agreement.ItemId);
        kit.Now = kit.Now.AddDays(1);
        await kit.SyncDueAsync();
        await kit.ChargeDueAsync();

        // Assert
        var issued = await kit.Harness.FindInvoiceAsync(revision.ItemId);
        Assert.Single(kit.Harness.ChargedCards);
        Assert.Equal((InvoiceStatus.Open, false), (issued.Status, issued.AutoCharge));
        Assert.True(issued.AmountDue > 0m);
        Assert.Null(await kit.ChargedOnAsync(issued.TransactionId));
    }

    // The editor refuses the tick; what saves the draft for another reason drops it, and saves.
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task ACharge_IsRefused_OnTheRevisionOfAnInvoiceWhosePaymentWasReturned(bool isMissed, bool isRevisedTwice)
    {
        // Arrange (revised twice: the first one is issued before billing knows it)
        await using var kit = await CreateAsync(new AgreementBillingSettings { DefaultCollectionMode = AgreementCollectionMode.AutoPay });
        kit.SetCard(true);
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        await kit.SyncAsync(agreement.ItemId);
        var id = Assert.Single(await kit.InvoicesAsync()).ItemId;
        await ReturnAsync(kit, (await kit.Harness.FindInvoiceAsync(id)).TransactionId);

        if (!isMissed)
        {
            await kit.RunAsync(async services =>
            {
                await services.GetRequiredService<AgreementBillingPayments>().ReopenAsync(agreement.ItemId, id, TestContext.Current.CancellationToken);

                return true;
            });
        }

        for (var i = 0; i < (isRevisedTwice ? 2 : 1); i++)
        {
            if (i > 0)
            {
                await RunAsync(kit, commands => commands.IssueAsync(id, TestContext.Current.CancellationToken));
            }

            await RunAsync(kit, commands => commands.ReviseAsync(id, TestContext.Current.CancellationToken));
            id = (await kit.InvoicesAsync()).Single(item => item.RevisionOfId == id).ItemId;
        }

        // Act
        var (result, saved) = await TickAsync(kit, id);
        await IssueAsync(kit, agreement.ItemId, id);
        await kit.ChargeDueAsync();

        // Assert
        Assert.Equal([nameof(Invoice.AutoCharge)], result.Errors.SelectMany(error => error.MemberNames));
        Assert.False(saved.AutoCharge);
        Assert.Single(kit.Harness.ChargedCards);
    }

    // It copied the charge of an invoice that was still to be charged.
    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, false, false)]
    [InlineData(true, true, false)]
    [InlineData(true, true, true)]
    public async Task ARevisionDraftedBeforeThePaymentWasReturned_IsNotCharged(bool isMissed, bool isIssuedFirst, bool isRevisedAgain)
    {
        // Arrange (drafted while the invoice waits for its charge; then it is charged, and the bank takes the money back)
        await using var kit = await CreateAsync(new AgreementBillingSettings { DefaultCollectionMode = AgreementCollectionMode.AutoPay });
        kit.SetCard(true);
        kit.RefuseSchedule = true;
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        var invoice = Assert.Single(await kit.InvoicesAsync());
        await RunAsync(kit, commands => commands.ReviseAsync(invoice.ItemId, TestContext.Current.CancellationToken));
        var revision = (await kit.InvoicesAsync()).Single(item => item.RevisionOfId == invoice.ItemId);
        kit.RefuseSchedule = false;
        kit.Now = kit.Now.AddHours(1);
        await kit.SyncAsync(agreement.ItemId);
        await kit.ChargeDueAsync();
        await kit.SyncAsync(agreement.ItemId);
        Assert.Equal((true, 1), (revision.AutoCharge, kit.Harness.ChargedCards.Count));
        await ReturnAsync(kit, invoice.TransactionId);

        if (!isMissed)
        {
            await kit.RunAsync(async services =>
            {
                await services.GetRequiredService<AgreementBillingPayments>().ReopenAsync(agreement.ItemId, invoice.ItemId, TestContext.Current.CancellationToken);

                return true;
            });
        }

        // Act
        if (isIssuedFirst)
        {
            await RunAsync(kit, commands => commands.IssueAsync(revision.ItemId, TestContext.Current.CancellationToken));
            await kit.ChargeDueAsync();
        }

        if (isRevisedAgain)
        {
            await RunAsync(kit, commands => commands.ReviseAsync(revision.ItemId, TestContext.Current.CancellationToken));
            revision = (await kit.InvoicesAsync()).Single(item => item.RevisionOfId == revision.ItemId);
        }

        kit.Now = kit.Now.AddDays(3);
        await kit.SyncDueAsync();

        if (!isIssuedFirst || isRevisedAgain)
        {
            await IssueAsync(kit, agreement.ItemId, revision.ItemId);
        }

        await kit.ChargeDueAsync();
        kit.Now = kit.Now.AddDays(3);
        await kit.SyncDueAsync();
        await kit.ChargeDueAsync();

        // Assert
        var record = await kit.FindAsync(agreement.ItemId);
        Assert.Single(kit.Harness.ChargedCards);
        Assert.Equal(AgreementInvoiceChargeState.Left, record.Invoices.Single(entry => entry.InvoiceId == revision.ItemId).ChargeState);
        Assert.Null(await kit.ChargedOnAsync((await kit.Harness.FindInvoiceAsync(revision.ItemId)).TransactionId));
        Assert.NotNull(record.OverdueSinceUtc);
    }

    // An unrelated draft credit note has billing write the draft down, with its charge on.
    [Theory]
    [InlineData("canceled", 0)]
    [InlineData("returned", 1)]
    [InlineData("left before", 0)]
    [InlineData("nothing", 1)]
    public async Task ARevisionWrittenDownAsADraft_IsChargedOnlyWhenItsInvoiceKeptItsCharge(string how, int charges)
    {
        // Arrange (November is suspended for a week and credited on a draft nobody issues; December is due ten days after)
        await using var kit = await CreateAsync(new AgreementBillingSettings { DefaultCollectionMode = AgreementCollectionMode.AutoPay, PaymentTermId = "ten-days" }, DueInTenDays);
        kit.SetCard(true);
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        await kit.SyncAsync(agreement.ItemId);
        var november = Assert.Single(await kit.InvoicesAsync()).ItemId;
        kit.Now = kit.Now.AddDays(1);
        await kit.ApplyAsync(agreement.ItemId, AgreementAction.Suspend);
        await kit.SyncAsync(agreement.ItemId);
        kit.Now = kit.Now.AddDays(7);
        await EndHoldAsync(kit, agreement.ItemId, "suspended");
        Assert.Single(await kit.CreditNotesAsync(november));

        while ((await kit.InvoicesAsync()).Count == 1)
        {
            kit.Now = kit.Now.AddDays(1);
            await kit.SyncDueAsync();
        }

        var original = (await kit.InvoicesAsync()).Single(item => item.ItemId != november);
        var revision = await ReviseAsync(kit, agreement.ItemId, original.ItemId);
        Assert.True(revision.AutoCharge);
        Assert.Contains((await kit.FindAsync(agreement.ItemId)).Invoices, entry => entry.InvoiceId == revision.ItemId);

        if (how == "returned")
        {
            kit.Now = kit.Now.AddDays(11);
            await kit.ChargeDueAsync();
            await kit.SyncAsync(agreement.ItemId);
            Assert.Single(kit.Harness.ChargedCards);
            await ReturnAsync(kit, original.TransactionId);
        }
        else if (how != "nothing")
        {
            await CancelChargeAsync(kit, original.TransactionId);
        }

        if (how == "left before")
        {
            await ChangeEntryAsync(kit, agreement.ItemId, entry => entry.ChargeState = AgreementInvoiceChargeState.Left, original.ItemId);
        }

        // Act (issued, and due, before billing looks again)
        await RunAsync(kit, commands => commands.IssueAsync(revision.ItemId, TestContext.Current.CancellationToken));
        kit.Now = kit.Now.AddDays(11);
        await kit.ChargeDueAsync();
        await kit.SyncAsync(agreement.ItemId);
        kit.Now = kit.Now.AddHours(2);
        await kit.ChargeDueAsync();
        await kit.SyncAsync(agreement.ItemId);

        // Assert
        Assert.Equal(charges, kit.Harness.ChargedCards.Count);
        Assert.Null(await kit.ChargedOnAsync((await kit.Harness.FindInvoiceAsync(revision.ItemId)).TransactionId));
    }

    // The charges of the day look at the debt of the invoice that was replaced first, and drop its charge.
    [Fact]
    public async Task ARevisionThatBillingSeesLate_IsChargedAsItsInvoiceWas()
    {
        // Arrange
        await using var kit = await CreateAsync(new AgreementBillingSettings { DefaultCollectionMode = AgreementCollectionMode.AutoPay, PaymentTermId = "ten-days" }, DueInTenDays);
        kit.SetCard(true);
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        await kit.SyncAsync(agreement.ItemId);
        var original = Assert.Single(await kit.InvoicesAsync());
        kit.Now = kit.Now.AddDays(5);

        // Act
        await RunAsync(kit, commands => commands.ReviseAsync(original.ItemId, TestContext.Current.CancellationToken));
        var revision = (await kit.InvoicesAsync()).Single(item => item.RevisionOfId == original.ItemId);
        await RunAsync(kit, commands => commands.IssueAsync(revision.ItemId, TestContext.Current.CancellationToken));
        kit.Now = kit.Now.AddDays(6);
        await kit.ChargeDueAsync();
        await kit.SyncAsync(agreement.ItemId);
        Assert.Empty(kit.Harness.ChargedCards);
        kit.Now = kit.Now.AddDays(5);
        await kit.ChargeDueAsync();

        // Assert
        Assert.Single(kit.Harness.ChargedCards);
        Assert.Equal(0m, (await kit.Harness.FindInvoiceAsync(revision.ItemId)).AmountDue);
    }

    // Billing wrote it down as closed, as nothing was owed, and no payment was taken back.
    [Fact]
    public async Task ARevisionOfAnInvoiceThatAskedForNothing_IsCharged()
    {
        // Arrange
        await using var kit = await CreateAsync(new AgreementBillingSettings { DefaultCollectionMode = AgreementCollectionMode.AutoPay, PaymentTermId = "ten-days" }, DueInTenDays);
        kit.SetCard(true);
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        await kit.SyncAsync(agreement.ItemId);
        var free = await ReviseAsync(kit, agreement.ItemId, Assert.Single(await kit.InvoicesAsync()).ItemId);
        await PriceAsync(free.ItemId, 0m);
        await IssueAsync(kit, agreement.ItemId, free.ItemId);
        Assert.True((await kit.FindAsync(agreement.ItemId)).Invoices.Single(entry => entry.InvoiceId == free.ItemId).IsClosed);

        // Act
        var revision = await ReviseAsync(kit, agreement.ItemId, free.ItemId);
        await PriceAsync(revision.ItemId, 300m);
        var (result, saved) = await TickAsync(kit, revision.ItemId);
        await RunAsync(kit, commands => commands.IssueAsync(revision.ItemId, TestContext.Current.CancellationToken));
        kit.Now = kit.Now.AddDays(11);
        await kit.ChargeDueAsync();
        await kit.SyncAsync(agreement.ItemId);
        kit.Now = kit.Now.AddHours(2);
        await kit.ChargeDueAsync();

        // Assert
        Assert.True(result.Succeeded, string.Join(" ", result.Errors));
        Assert.True(saved.AutoCharge);
        Assert.Single(kit.Harness.ChargedCards);

        Task PriceAsync(string id, decimal price)
            => kit.RunAsync(async services =>
            {
                var invoices = services.GetRequiredService<IInvoiceManager>();
                var draft = await invoices.FindByIdAsync(id, TestContext.Current.CancellationToken);
                draft.Lines.Single().UnitPrice = price;
                await invoices.UpdateAsync(draft, cancellationToken: TestContext.Current.CancellationToken);

                return true;
            });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheRevisionOfAReinstatedInvoice_IsNotCharged(bool isSeen)
    {
        // Arrange
        await using var kit = await CreateAsync(new AgreementBillingSettings { DefaultCollectionMode = AgreementCollectionMode.AutoPay, PaymentTermId = "ten-days" }, DueInTenDays);
        kit.SetCard(true);
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        await kit.SyncAsync(agreement.ItemId);
        var original = Assert.Single(await kit.InvoicesAsync());
        await RunAsync(kit, commands => commands.WriteOffAsync(original.ItemId, "They closed", TestContext.Current.CancellationToken));
        await kit.SyncAsync(agreement.ItemId);
        await RunAsync(kit, commands => commands.ReinstateAsync(original.ItemId, "They are back", TestContext.Current.CancellationToken));

        if (isSeen)
        {
            await kit.RunAsync(async services =>
            {
                await services.GetRequiredService<AgreementBillingPayments>().ReopenAsync(agreement.ItemId, original.ItemId, TestContext.Current.CancellationToken);

                return true;
            });
        }

        // Act
        await RunAsync(kit, commands => commands.ReviseAsync(original.ItemId, TestContext.Current.CancellationToken));
        var revision = (await kit.InvoicesAsync()).Single(item => item.RevisionOfId == original.ItemId);
        var (result, _) = await TickAsync(kit, revision.ItemId);
        await IssueAsync(kit, agreement.ItemId, revision.ItemId);
        kit.Now = kit.Now.AddDays(11);
        await kit.ChargeDueAsync();
        await kit.SyncAsync(agreement.ItemId);

        // Assert
        Assert.Equal([nameof(Invoice.AutoCharge)], result.Errors.SelectMany(error => error.MemberNames));
        Assert.Empty(kit.Harness.ChargedCards);
    }

    // To change how the agreement is collected wouldn't help, so the editor doesn't say it.
    [Fact]
    public async Task ACharge_IsRefusedForTheReturn_AlsoWhenTheAgreementIsCollectedByHand()
    {
        // Arrange
        await using var kit = await CreateAsync(new AgreementBillingSettings { DefaultCollectionMode = AgreementCollectionMode.AutoPay });
        kit.SetCard(true);
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        await ReturnAndHoldAsync(kit, agreement.ItemId, "by hand");
        var revision = await ReviseAsync(kit, agreement.ItemId, Assert.Single(await kit.InvoicesAsync()).ItemId);

        // Act
        var (result, _) = await TickAsync(kit, revision.ItemId);

        // Assert
        Assert.Contains("was returned", Assert.Single(result.Errors).ErrorMessage, StringComparison.Ordinal);
    }

    // The return was missed, and the invoice it was for is revised before the hourly run finds it.
    [Fact]
    public async Task ARevisionOfAReturnedInvoiceNobodyToldOf_IsNotChargedAfterTheCredit()
    {
        // Arrange
        await using var kit = await CreateAsync(new AgreementBillingSettings { DefaultCollectionMode = AgreementCollectionMode.AutoPay });
        kit.SetCard(true);
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        await kit.SyncAsync(agreement.ItemId);
        var invoice = Assert.Single(await kit.InvoicesAsync());
        kit.Now = kit.Now.AddDays(1);
        await kit.ApplyAsync(agreement.ItemId, AgreementAction.Suspend);
        await ReturnAsync(kit, invoice.TransactionId);
        Assert.True((await kit.FindAsync(agreement.ItemId)).Invoices.Single().IsClosed);

        // Act
        await RunAsync(kit, commands => commands.ReviseAsync(invoice.ItemId, TestContext.Current.CancellationToken));
        var revision = (await kit.InvoicesAsync()).Single(item => item.RevisionOfId == invoice.ItemId);
        await kit.SyncAsync(agreement.ItemId);
        await IssueAsync(kit, agreement.ItemId, revision.ItemId);
        kit.Now = kit.Now.AddDays(7);
        await EndHoldAsync(kit, agreement.ItemId, "suspended");
        await CreditAsync(kit, agreement.ItemId);
        kit.Now = kit.Now.AddDays(1);
        await kit.SyncDueAsync();
        await kit.ChargeDueAsync();

        // Assert
        Assert.Single(kit.Harness.ChargedCards);
        Assert.True((await kit.Harness.FindInvoiceAsync(revision.ItemId)).AmountDue > 0m);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnInvoiceWhosePaymentWasReturned_IsSentOnlyWhereInvoicesAre(bool sends)
    {
        // Arrange (due on issue, and paid with the card, so it was never sent)
        await using var kit = await CreateAsync(new AgreementBillingSettings { DefaultCollectionMode = AgreementCollectionMode.AutoPay, SendInvoices = sends });
        kit.SetCard(true);
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        await kit.SyncAsync(agreement.ItemId);
        var invoice = Assert.Single(await kit.InvoicesAsync());
        await ReturnAsync(kit, invoice.TransactionId);
        kit.Now = kit.Now.AddDays(3);

        // Act
        await kit.SyncDueAsync();

        // Assert
        var entry = Assert.Single((await kit.FindAsync(agreement.ItemId)).Invoices);
        Assert.Null(invoice.SentUtc);
        Assert.Equal((AgreementInvoiceChargeState.Left, sends ? 1 : 0), (entry.ChargeState, entry.SendTries));
    }

    [Fact]
    public async Task AFinishedAgreement_IsLookedAtUntilWhatWasReturnedIsPaid()
    {
        // Arrange (over, paid and settled)
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item =>
        {
            item.EndDate = new DateOnly(2026, 11, 30);
            item.Additions = [Line()];
        });
        var invoice = Assert.Single(await kit.InvoicesAsync());
        await PayAsync(kit, invoice.TransactionId, invoice.AmountDue);
        kit.Now = new DateTime(2027, 3, 1, 12, 0, 0, DateTimeKind.Utc);
        await kit.RunLifecycleAsync();
        kit.Now = kit.Now.AddDays(10);
        await kit.RunLifecycleAsync();
        await kit.SyncDueAsync();
        await kit.SyncDueAsync();
        var isSettled = (await kit.FindAsync(agreement.ItemId)).IsSettled;

        // Act (the site stops before the run that follows)
        await ReturnAsync(kit, invoice.TransactionId);
        await kit.RunAsync(async services =>
        {
            await services.GetRequiredService<AgreementBillingPayments>().ReopenAsync(agreement.ItemId, invoice.ItemId, TestContext.Current.CancellationToken);

            return true;
        });
        var reopened = await kit.FindAsync(agreement.ItemId);
        await kit.SyncDueAsync();

        // Assert
        Assert.Equal((true, false), (isSettled, reopened.IsSettled));
        Assert.NotNull((await kit.FindAsync(agreement.ItemId)).OverdueSinceUtc);
    }

    // Staff forgive a part, and the customer pays what is left before anyone looks again.
    [Theory]
    [InlineData("a part is taken off, and the rest paid", false)]
    [InlineData("a part is paid, and the rest taken off", true)]
    public async Task WhatStaffTakeOff_CountsAsPaidOnlyWhenTheRestIsPaid(string how, bool endedUnpaid)
    {
        // Arrange (due on issue)
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        var invoice = Assert.Single(await kit.InvoicesAsync());
        kit.Now = kit.Now.AddDays(3);
        await kit.SyncDueAsync();

        // Act
        if (endedUnpaid)
        {
            await PayAsync(kit, invoice.TransactionId, invoice.AmountDue - 50m);
            await TakeOffAsync(50m);
        }
        else
        {
            await TakeOffAsync(50m);
            await PayAsync(kit, invoice.TransactionId, invoice.AmountDue - 50m);
        }

        await kit.SyncDueAsync();

        // Assert
        var record = await kit.FindAsync(agreement.ItemId);
        Assert.False(string.IsNullOrEmpty(how));
        Assert.Equal((null, endedUnpaid), (record.OverdueSinceUtc, record.OverdueEndedUnpaid));

        async Task TakeOffAsync(decimal amount)
        {
            var adjusted = await kit.Harness.OnLedgerAsync(ledger => ledger.AdjustAsync(invoice.TransactionId, amount, TransactionAdjustmentKind.Waiver, "Goodwill", TestContext.Current.CancellationToken));
            Assert.True(adjusted.Succeeded, string.Join(" ", adjusted.Errors));
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AWrittenOffInvoice_IsFollowedAgainOnlyOnceItIsReinstated(bool isReinstated)
    {
        // Arrange (due on issue)
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        var invoice = Assert.Single(await kit.InvoicesAsync());
        kit.Now = kit.Now.AddDays(3);
        await RunAsync(kit, commands => commands.WriteOffAsync(invoice.ItemId, "They closed", TestContext.Current.CancellationToken));
        await kit.SyncDueAsync();

        // Act
        if (isReinstated)
        {
            await RunAsync(kit, commands => commands.ReinstateAsync(invoice.ItemId, "They are back", TestContext.Current.CancellationToken));
        }

        await kit.SyncDueAsync();

        // Assert
        Assert.Equal(isReinstated, (await kit.FindAsync(agreement.ItemId)).OverdueSinceUtc.HasValue);
    }

    [Theory]
    [InlineData("paid", false, "Clear")]
    [InlineData("overdue", false, "Overdue")]
    [InlineData("overdue and paid by a debit", false, "OnItsWay")]
    [InlineData("suspended and paid", false, "Suspended")]
    [InlineData("another is overdue", false, "Clear")]
    [InlineData("another is overdue", true, "Overdue")]
    [InlineData("another is suspended", false, "Clear")]
    [InlineData("another is suspended", true, "Suspended")]
    [InlineData("another account's is overdue", true, "Clear")]
    public async Task TheTask_TellsWhatIsOverdue(string how, bool ofAccount, string expected)
    {
        // Arrange (due on issue)
        string inFlight = null;
        await using var kit = await CreateAsync(configure: services =>
        {
            var payments = new Mock<IPaymentsInFlight>();
            payments
                .Setup(service => service.FindAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((string id, CancellationToken _) => id == inFlight ? new PaymentAttempt { ItemId = "attempt-1" } : null);
            services.AddSingleton(payments.Object);
        });
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        var invoice = Assert.Single(await kit.InvoicesAsync());

        if (how.StartsWith("another", StringComparison.Ordinal))
        {
            var other = await kit.CreateAgreementAsync(item =>
            {
                item.AccountId = how.Contains("account", StringComparison.Ordinal) ? "account-2" : AccountId;
                item.Additions = [Line()];
            });

            if (how.Contains("suspended", StringComparison.Ordinal))
            {
                var second = (await kit.InvoicesAsync()).Single(item => item.ItemId != invoice.ItemId);
                await PayAsync(kit, second.TransactionId, second.AmountDue);
                await kit.ApplyAsync(other.ItemId, AgreementAction.Suspend);
            }
        }

        if (!how.StartsWith("overdue", StringComparison.Ordinal))
        {
            await PayAsync(kit, invoice.TransactionId, invoice.AmountDue);
        }

        kit.Now = kit.Now.AddDays(3);
        await kit.SyncDueAsync();

        if (how == "suspended and paid")
        {
            await kit.ApplyAsync(agreement.ItemId, AgreementAction.Suspend);
        }

        inFlight = how == "overdue and paid by a debit" ? invoice.TransactionId : null;

        // Act and assert
        Assert.Equal(expected, await CheckAsync(kit, agreement.ItemId, AgreementPaymentsCheck.Overdue, ofAccount));
    }

    // What is late is being paid, and the rest isn't due yet.
    [Theory]
    [InlineData(0, "OnItsWay")]
    [InlineData(1, "Overdue")]
    public async Task TheTask_CountsOnlyThePartsThatAreLate(int partInFlight, string expected)
    {
        // Arrange: $100 due on December 1, and $200 on December 20.
        string inFlight = null;
        await using var kit = await CreateAsync(configure: services =>
        {
            var payments = new Mock<IPaymentsInFlight>();
            payments
                .Setup(service => service.FindAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((string id, CancellationToken _) => id == inFlight ? new PaymentAttempt { ItemId = "attempt-1" } : null);
            services.AddSingleton(payments.Object);
        });
        var agreement = await kit.CreateAgreementAsync(item =>
        {
            item.EndDate = new DateOnly(2026, 11, 30);
            item.Additions = [Line()];
        });
        kit.SetCard(true);
        var parts = await AgreementCollectionTests.SplitAsync(kit, Assert.Single(await kit.InvoicesAsync()).ItemId);
        kit.Now = new DateTime(2026, 12, 5, 9, 0, 0, DateTimeKind.Utc);
        await kit.SyncDueAsync();

        // Act
        inFlight = parts[partInFlight];

        // Assert
        Assert.Equal(expected, await CheckAsync(kit, agreement.ItemId, AgreementPaymentsCheck.Overdue, ofAccount: false));
    }

    [Theory]
    [InlineData(AgreementCollectionMode.AutoPay, false, null, "Missing")]
    [InlineData(AgreementCollectionMode.AutoPay, true, null, "Clear")]
    [InlineData(AgreementCollectionMode.Manual, false, null, "Clear")]
    [InlineData(AgreementCollectionMode.AutoPay, false, AgreementAction.Suspend, "Missing")]
    [InlineData(AgreementCollectionMode.AutoPay, false, AgreementAction.Cancel, "Clear")]
    public async Task TheTask_TellsWhetherAPaymentMethodIsMissing(AgreementCollectionMode mode, bool hasCard, AgreementAction? action, string expected)
    {
        // Arrange
        await using var kit = await CreateAsync();
        kit.SetCard(hasCard);
        var agreement = await kit.CreateAgreementAsync(item =>
        {
            item.Additions = [Line()];
            item.Put(new AgreementBillingTerms { CollectionMode = mode });
        });

        if (action is { } apply)
        {
            await kit.ApplyAsync(agreement.ItemId, apply);
        }

        // Act and assert
        Assert.Equal(expected, await CheckAsync(kit, agreement.ItemId, AgreementPaymentsCheck.PaymentMethod, ofAccount: false));
    }

    [Theory]
    [InlineData(AgreementPaymentsCheck.Overdue)]
    [InlineData(AgreementPaymentsCheck.PaymentMethod)]
    public async Task TheTask_FailsWithoutAnAgreement(AgreementPaymentsCheck check)
    {
        // Arrange
        await using var kit = await CreateAsync();

        // Act and assert
        Assert.Equal("Failed", await CheckAsync(kit, "gone", check, ofAccount: true));
        Assert.Equal("Failed", await CheckAsync(kit, null, check, ofAccount: false));
    }

    // Suspended over the end of a month, or of its term, days before today are billed once it is resumed. A customer who pays
    // while signed in starts the workflow that resumes it, but they may issue no invoice.
    [Theory]
    [InlineData("daily", 20)]
    [InlineData("daily", 33)]
    [InlineData("arrears", 33)]
    [InlineData("whole", 33)]
    [InlineData("renews", 33)]
    public async Task ResumedForACustomerSignedIn(string how, int daysOff)
    {
        // Arrange
        var customer = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "pat")], "Test"));
        await using var kit = await AgreementChangePermissionTests.CreateKitAsync(() => false, isUser: true, customer);
        var agreement = await kit.CreateAgreementAsync(item =>
        {
            item.Additions = [Line(timing: how == "arrears" ? AdditionTiming.Arrears : AdditionTiming.Advance, proRata: how == "whole" ? AdditionProRata.None : AdditionProRata.Daily)];

            if (how == "renews")
            {
                item.EndDate = new DateOnly(2026, 11, 30);
                item.RenewalPolicy = new AgreementRenewalPolicy { AutoRenew = true, TermMonths = 12 };
            }
        });
        await kit.ApplyAsync(agreement.ItemId, AgreementAction.Suspend);
        kit.Now = kit.Now.AddDays(daysOff);
        await kit.SyncDueAsync();

        // Act
        var resumed = await kit.RunAsync(services => services.GetRequiredService<IAgreementLifecycleService>().ApplyAsync(agreement.ItemId, AgreementAction.Resume, TestContext.Current.CancellationToken));

        // Assert
        Assert.True(resumed.Succeeded, string.Join(" ", resumed.Errors));
    }

    private static Task<string> CheckAsync(AgreementBillingKit kit, string agreementId, AgreementPaymentsCheck check, bool ofAccount)
        => kit.RunAsync(async services =>
        {
            var expressions = new Mock<IWorkflowExpressionEvaluator>();
            expressions
                .Setup(evaluator => evaluator.EvaluateAsync(It.IsAny<WorkflowExpression<string>>(), It.IsAny<WorkflowExecutionContext>(), It.IsAny<System.Text.Encodings.Web.TextEncoder>()))
                .ReturnsAsync((WorkflowExpression<string> expression, WorkflowExecutionContext _, System.Text.Encodings.Web.TextEncoder _) => expression.Expression);
            var task = new CheckAgreementPaymentsTask(services, expressions.Object, new PassThroughStringLocalizer<CheckAgreementPaymentsTask>())
            {
                AgreementId = agreementId,
                Check = check,
                AllOfAccount = ofAccount,
            };
            var workflow = new WorkflowExecutionContext(new WorkflowType(), new Workflow { WorkflowId = "w" }, null, null, null, [], null, []);
            var result = await task.ExecuteAsync(workflow, null);
            var outcome = Assert.Single(result.Outcomes);
            Assert.Contains(outcome, task.GetPossibleOutcomes(workflow, null).Select(possible => possible.Name));

            return outcome;
        });

    private static async Task<TransactionCommandResult> PayAsync(AgreementBillingKit kit, string transactionId, decimal amount)
    {
        var paid = await kit.Harness.OnLedgerAsync(ledger => ledger.RecordPaymentAsync(transactionId, new TransactionPaymentRequest { Amount = amount }, TestContext.Current.CancellationToken));
        Assert.True(paid.Succeeded, string.Join(" ", paid.Errors));

        return paid;
    }

    private static Task<bool> ChangeEntryAsync(AgreementBillingKit kit, string agreementId, Action<AgreementBillingInvoice> change, string invoiceId = null)
        => kit.RunAsync(async services =>
        {
            var record = await services.GetRequiredService<AgreementBillingStore>().FindByIdAsync(agreementId);
            change(record.Invoices.Single(entry => invoiceId is null || entry.InvoiceId == invoiceId));
            await AgreementBillingWork.SaveAsync(services, record, TestContext.Current.CancellationToken);

            return true;
        });

    // Asks for the charge as the editor does, which stops here when it is refused, then saves as anything else does.
    private static Task<(ValidationResultDetails Result, Invoice Saved)> TickAsync(AgreementBillingKit kit, string invoiceId)
        => kit.RunAsync(async services =>
        {
            var invoices = services.GetRequiredService<IInvoiceManager>();
            var draft = await invoices.FindByIdAsync(invoiceId, TestContext.Current.CancellationToken);
            draft.AutoCharge = true;
            var result = await invoices.ValidateAsync(draft, TestContext.Current.CancellationToken);
            await invoices.UpdateAsync(draft, cancellationToken: TestContext.Current.CancellationToken);

            return (result, draft);
        });

    private static async Task CancelChargeAsync(AgreementBillingKit kit, string transactionId)
    {
        var canceled = await kit.RunAsync(services => services.GetRequiredService<ISavedPaymentMethodChargeService>().CancelAsync(transactionId, TestContext.Current.CancellationToken));
        Assert.True(canceled.Succeeded, string.Join(" ", canceled.Errors));
    }

    private static async Task ReturnAndHoldAsync(AgreementBillingKit kit, string agreementId, string how)
    {
        await kit.SyncAsync(agreementId);
        await ReturnAsync(kit, Assert.Single(await kit.InvoicesAsync()).TransactionId);
        await kit.SyncAsync(agreementId);
        kit.Now = kit.Now.AddDays(1);

        if (how == "suspended")
        {
            await kit.ApplyAsync(agreementId, AgreementAction.Suspend);
        }
        else
        {
            await kit.CollectAsync(agreementId, AgreementCollectionMode.Manual);
        }

        await kit.SyncAsync(agreementId);
    }

    private static async Task EndHoldAsync(AgreementBillingKit kit, string agreementId, string how)
    {
        if (how == "suspended")
        {
            await kit.ApplyAsync(agreementId, AgreementAction.Resume);
        }
        else
        {
            await kit.CollectAsync(agreementId, AgreementCollectionMode.AutoPay);
        }

        await kit.SyncAsync(agreementId);
    }

    private static async Task CreditAsync(AgreementBillingKit kit, string agreementId)
    {
        foreach (var invoice in await kit.InvoicesAsync())
        {
            foreach (var note in await kit.CreditNotesAsync(invoice.ItemId))
            {
                await kit.IssueCreditNoteAsync(note.ItemId);
            }
        }

        await kit.SyncAsync(agreementId);
    }

    private static async Task<Invoice> ReviseAsync(AgreementBillingKit kit, string agreementId, string invoiceId)
    {
        await RunAsync(kit, commands => commands.ReviseAsync(invoiceId, TestContext.Current.CancellationToken));
        await kit.SyncAsync(agreementId);

        return (await kit.InvoicesAsync()).Single(item => item.RevisionOfId == invoiceId);
    }

    private static async Task IssueAsync(AgreementBillingKit kit, string agreementId, string invoiceId)
    {
        await RunAsync(kit, commands => commands.IssueAsync(invoiceId, TestContext.Current.CancellationToken));
        await kit.SyncAsync(agreementId);
    }

    // As a bank does: what was paid with a card or a debit is returned, what was written down by hand is taken back.
    private static async Task ReturnAsync(AgreementBillingKit kit, string transactionId)
    {
        var payment = (await kit.Harness.FindTransactionAsync(transactionId)).Events.Last(entry => entry.Type == TransactionEventType.PaymentRecorded);
        var returned = await kit.Harness.OnLedgerAsync(ledger => string.IsNullOrEmpty(payment.PaymentAttemptId)
            ? ledger.ReverseAsync(transactionId, payment.Id, "R10", TestContext.Current.CancellationToken)
            : ledger.RecordPaymentReturnAsync(transactionId, payment.PaymentAttemptId, "R10", "Not authorized", TestContext.Current.CancellationToken));
        Assert.True(returned.Succeeded, string.Join(" ", returned.Errors));
    }

    private static async Task RunAsync(AgreementBillingKit kit, Func<IInvoiceCommandService, Task<InvoiceCommandResult>> command)
    {
        var result = await kit.Harness.RunAsync(command);
        Assert.True(result.Succeeded, string.Join(" ", result.Errors));
    }
}
