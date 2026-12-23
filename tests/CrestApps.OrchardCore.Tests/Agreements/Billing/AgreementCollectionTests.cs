using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Invoicing;
using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Invoicing.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;
using static CrestApps.OrchardCore.Tests.Agreements.Billing.AgreementBillingKit;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Agreements.Billing;

/// <summary>
/// How the invoices of an agreement are collected once that changes: by hand nothing is charged, whatever was scheduled or
/// drafted before; automatically again, what is still open is; and a charge someone took off stays off.
/// </summary>
public sealed class AgreementCollectionTests
{
    private static readonly AgreementBillingSettings _automatic = new() { DefaultCollectionMode = AgreementCollectionMode.AutoPay };
    private static readonly AgreementBillingSettings _automaticInTenDays = new() { DefaultCollectionMode = AgreementCollectionMode.AutoPay, PaymentTermId = "ten-days" };
    private static readonly AgreementBillingSettings _byHandInTenDays = new() { DefaultCollectionMode = AgreementCollectionMode.Manual, PaymentTermId = "ten-days" };

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SwitchedToByHand_AnInvoiceWaitingForApproval_IsNotChargedOnceItIsApproved(bool wasRejected)
    {
        // Arrange
        await using var kit = await CreateAsync(_automatic);
        kit.SetCard(true);
        await kit.SetApprovalAsync(50m);
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        var waiting = Assert.Single(await kit.InvoicesAsync());

        if (wasRejected)
        {
            await OnInvoiceAsync(kit, commands => commands.RejectAsync(waiting.ItemId, "sam", "Wrong month", TestContext.Current.CancellationToken));
        }

        // Act
        var switched = await kit.CollectAsync(agreement.ItemId, AgreementCollectionMode.Manual);

        if (wasRejected)
        {
            await OnInvoiceAsync(kit, commands => commands.SubmitForApprovalAsync(waiting.ItemId, "pat", TestContext.Current.CancellationToken));
        }

        await OnInvoiceAsync(kit, commands => commands.ApproveAsync(waiting.ItemId, "sam", TestContext.Current.CancellationToken));
        await kit.SyncAsync(agreement.ItemId);

        // Assert
        var invoice = Assert.Single(await kit.InvoicesAsync());
        Assert.True(switched.Succeeded, string.Join(" ", switched.Errors));
        Assert.Equal((InvoiceStatus.PendingApproval, true), (waiting.Status, waiting.AutoCharge));
        Assert.Equal((InvoiceStatus.Open, false, InvoiceSettlement.Unpaid), (invoice.Status, invoice.AutoCharge, invoice.Settlement));
        Assert.Empty(kit.Harness.ChargedCards);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SwitchedToByHand_ARevision_IsNotCharged_WheneverItIsDrafted(bool isDraftedAfter)
    {
        // Arrange (nothing to charge at first, so the invoice stays open)
        await using var kit = await CreateAsync(_automatic);
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        var original = Assert.Single(await kit.InvoicesAsync());
        Invoice revision = null;

        // Act
        if (!isDraftedAfter)
        {
            revision = await OnInvoiceAsync(kit, commands => commands.ReviseAsync(original.ItemId, TestContext.Current.CancellationToken));
        }

        await kit.CollectAsync(agreement.ItemId, AgreementCollectionMode.Manual);
        revision ??= await OnInvoiceAsync(kit, commands => commands.ReviseAsync(original.ItemId, TestContext.Current.CancellationToken));
        kit.SetCard(true);
        await OnInvoiceAsync(kit, commands => commands.IssueAsync(revision.ItemId, TestContext.Current.CancellationToken));
        await kit.SyncAsync(agreement.ItemId);

        // Assert
        var issued = (await kit.InvoicesAsync()).Single(invoice => invoice.ItemId == revision.ItemId);
        Assert.Equal((InvoiceStatus.Open, false, InvoiceSettlement.Unpaid), (issued.Status, issued.AutoCharge, issued.Settlement));
        Assert.Empty(kit.Harness.ChargedCards);
    }

    [Fact]
    public async Task SwitchedToByHandAndBack_AChargeThatWaitsForItsDueDate_IsTakenOffAndPutBack()
    {
        // Arrange
        await using var kit = await CreateAsync(_automaticInTenDays, DueInTenDays);
        kit.SetCard(true);
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        var invoice = Assert.Single(await kit.InvoicesAsync());
        var before = await kit.ChargedOnAsync(invoice.TransactionId);

        // Act
        await kit.CollectAsync(agreement.ItemId, AgreementCollectionMode.Manual);
        var byHand = await kit.ChargedOnAsync(invoice.TransactionId);
        await kit.CollectAsync(agreement.ItemId, AgreementCollectionMode.AutoPay);
        var after = await kit.ChargedOnAsync(invoice.TransactionId);
        var early = kit.Harness.ChargedCards.Count;
        kit.Now = new DateTime(2026, 11, 23, 9, 0, 0, DateTimeKind.Utc);
        await kit.ChargeDueAsync();
        await kit.SyncAsync(agreement.ItemId);

        // Assert
        Assert.Equal(new DateTime(2026, 11, 23, 0, 0, 0, DateTimeKind.Utc), before);
        Assert.Null(byHand);
        Assert.Equal((before, 0), (after, early));
        Assert.Equal(["card-1"], kit.Harness.ChargedCards);
        Assert.Equal(InvoiceSettlement.Paid, Assert.Single(await kit.InvoicesAsync()).Settlement);
    }

    [Fact]
    public async Task SwitchedToByHandAndBack_WhatIsDueAlready_IsChargedOnce()
    {
        // Arrange (no card when it was issued)
        await using var kit = await CreateAsync(_automatic);
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        await kit.CollectAsync(agreement.ItemId, AgreementCollectionMode.Manual);
        kit.SetCard(true);
        await kit.SyncAsync(agreement.ItemId);
        var byHand = kit.Harness.ChargedCards.Count;

        // Act
        await kit.CollectAsync(agreement.ItemId, AgreementCollectionMode.AutoPay);
        await kit.SyncAsync(agreement.ItemId);

        // Assert
        Assert.Equal(0, byHand);
        Assert.Equal(["card-1"], kit.Harness.ChargedCards);
        Assert.Equal(InvoiceSettlement.Paid, Assert.Single(await kit.InvoicesAsync()).Settlement);
    }

    [Fact]
    public async Task SwitchedToByHandAndBack_APaymentSchedule_IsFollowedPartByPart()
    {
        // Arrange (someone splits the invoice in two; only the second part is charged automatically)
        await using var kit = await CreateAsync(_automaticInTenDays, DueInTenDays);
        kit.SetCard(true);
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        var invoice = Assert.Single(await kit.InvoicesAsync());
        var parts = await SplitAsync(kit, invoice.ItemId);
        await kit.SyncAsync(agreement.ItemId);

        // Act
        await kit.CollectAsync(agreement.ItemId, AgreementCollectionMode.Manual);
        var byHand = await kit.ChargedOnAsync(parts[1]);
        await kit.CollectAsync(agreement.ItemId, AgreementCollectionMode.AutoPay);

        // Assert
        Assert.Null(byHand);
        Assert.Null(await kit.ChargedOnAsync(parts[0]));
        Assert.Equal(new DateTime(2026, 12, 20, 0, 0, 0, DateTimeKind.Utc), await kit.ChargedOnAsync(parts[1]));
        Assert.Empty(kit.Harness.ChargedCards);
    }

    [Fact]
    public async Task AChargeThatCantBeTakenOff_IsReported_AndTriedUntilItIs()
    {
        // Arrange
        await using var kit = await CreateAsync(_automaticInTenDays, DueInTenDays);
        kit.SetCard(true);
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        var invoice = Assert.Single(await kit.InvoicesAsync());

        // Act
        kit.RefuseCancel = true;
        var refused = await kit.CollectAsync(agreement.ItemId, AgreementCollectionMode.Manual);
        var still = await kit.ChargedOnAsync(invoice.TransactionId);
        var record = await kit.FindAsync(agreement.ItemId);
        kit.RefuseCancel = false;
        await kit.SyncDueAsync();

        // Assert
        Assert.False(refused.Succeeded);
        Assert.NotNull(still);
        Assert.Equal(AgreementCollectionMode.Manual, record.CollectionMode);
        Assert.Null(await kit.ChargedOnAsync(invoice.TransactionId));
    }

    [Fact]
    public async Task StartedByHand_WinsOverWhatTheAgreementSaid_AndTakesItsChargesOff()
    {
        // Arrange
        await using var kit = await CreateAsync(_automaticInTenDays, DueInTenDays);
        kit.SetCard(true);
        var agreement = await kit.CreateAgreementAsync(item =>
        {
            item.Additions = [Line()];
            item.Put(new AgreementBillingTerms { CollectionMode = AgreementCollectionMode.AutoPay });
        });
        var invoice = Assert.Single(await kit.InvoicesAsync());

        // Act
        var started = await kit.RunAsync(services => services.GetRequiredService<IAgreementBillingService>().StartAsync(agreement.ItemId, new AgreementBillingStart { CollectionMode = AgreementCollectionMode.Manual }));
        await kit.SyncAsync(agreement.ItemId);

        // Assert
        Assert.True(started.Succeeded, string.Join(" ", started.Errors));
        Assert.True((await kit.FindAgreementAsync(agreement.ItemId)).TryGet<AgreementBillingTerms>(out var terms));
        Assert.Equal((AgreementCollectionMode.Manual, AgreementCollectionMode.Manual), (terms.CollectionMode, (await kit.FindAsync(agreement.ItemId)).CollectionMode));
        Assert.Null(await kit.ChargedOnAsync(invoice.TransactionId));
    }

    [Fact]
    public async Task AChargeTakenOffByHand_StaysOff_WhenAPaymentMethodComesBack()
    {
        // Arrange
        await using var kit = await CreateAsync(_automaticInTenDays, DueInTenDays);
        kit.SetCard(true);
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        var invoice = Assert.Single(await kit.InvoicesAsync());
        await kit.RunAsync(services => services.GetRequiredService<ISavedPaymentMethodChargeService>().CancelAsync(invoice.TransactionId, TestContext.Current.CancellationToken));

        // Act
        kit.SetCard(false);
        await kit.SyncAsync(agreement.ItemId);
        kit.SetCard(true);
        await kit.SyncAsync(agreement.ItemId);
        kit.Now = new DateTime(2026, 11, 24, 9, 0, 0, DateTimeKind.Utc);
        await kit.SyncAsync(agreement.ItemId);

        // Assert
        Assert.Equal(["Missing", "Completed"], kit.Told.Take(2));
        Assert.Null(await kit.ChargedOnAsync(invoice.TransactionId));
        Assert.Empty(kit.Harness.ChargedCards);
    }

    [Fact]
    public async Task AChargeGivenUpForWantOfAPaymentMethod_IsMadeOnceThereIsOne()
    {
        // Arrange (the card is gone when the charge is due)
        await using var kit = await CreateAsync(_automaticInTenDays, DueInTenDays);
        kit.SetCard(true);
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        kit.SetCard(false);
        await kit.SyncAsync(agreement.ItemId);
        kit.Harness.ChargeOutcomes.Enqueue(SavedPaymentMethodChargeStatus.NotCharged);
        kit.Now = new DateTime(2026, 11, 23, 9, 0, 0, DateTimeKind.Utc);
        await kit.ChargeDueAsync();
        await kit.SyncAsync(agreement.ItemId);
        var unpaid = Assert.Single(await kit.InvoicesAsync()).Settlement;

        // Act
        kit.SetCard(true);
        await kit.SyncAsync(agreement.ItemId);
        await kit.SyncAsync(agreement.ItemId);

        // Assert
        Assert.Equal((InvoiceSettlement.Unpaid, InvoiceSettlement.Paid), (unpaid, Assert.Single(await kit.InvoicesAsync()).Settlement));
        Assert.Equal("card-1", kit.Harness.ChargedCards[^1]);
    }

    [Theory]
    [InlineData(AgreementCollectionMode.Manual)]
    [InlineData(null)]
    public async Task APaymentMethodNoLongerNeeded_IsNotToldToBeSetUp(AgreementCollectionMode? mode)
    {
        // Arrange
        await using var kit = await CreateAsync(_automatic);
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        var missing = await kit.FindAsync(agreement.ItemId);

        // Act (collected by hand, or over with nothing left to pay)
        if (mode is { } byHand)
        {
            await kit.CollectAsync(agreement.ItemId, byHand);
        }
        else
        {
            var invoice = Assert.Single(await kit.InvoicesAsync());
            await kit.Harness.OnLedgerAsync(ledger => ledger.RecordOfflinePaymentAsync(invoice.TransactionId, 300m, "check", null, TestContext.Current.CancellationToken));
            await kit.ApplyAsync(agreement.ItemId, AgreementAction.Cancel);
            await kit.SyncAsync(agreement.ItemId);
        }

        // Assert
        Assert.NotNull(missing.PaymentSetupMissingSinceUtc);
        Assert.Null((await kit.FindAsync(agreement.ItemId)).PaymentSetupMissingSinceUtc);
        Assert.Equal(["Missing"], kit.Told);
    }

    [Fact]
    public async Task AnExpiredCard_IsNoPaymentMethod()
    {
        // Arrange
        await using var kit = await CreateAsync(_automatic);
        kit.SetCard(true, expires: 2025);

        // Act
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);

        // Assert
        Assert.NotNull((await kit.FindAsync(agreement.ItemId)).PaymentSetupMissingSinceUtc);
        Assert.Equal(["Missing"], kit.Told);
        Assert.Empty(kit.Harness.ChargedCards);
    }

    // The agreement it renews was never billed here, so nobody chose how it is collected.
    [Fact]
    public async Task TheRenewalOfAnAgreementThatWasNeverBilled_IsCollectedByHand()
    {
        // Arrange
        await using var kit = await CreateAsync(_automatic);
        kit.SetCard(true);
        var agreement = await kit.CreateAgreementAsync(item =>
        {
            item.EndDate = new DateOnly(2026, 11, 30);
            item.Additions = [Line()];
        }, tell: false);

        // Act
        kit.Now = new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc);
        var renewed = await kit.RunAsync(services => services.GetRequiredService<IAgreementRenewalService>().RenewAsync(agreement.ItemId));
        var started = await kit.RunAsync(services => services.GetRequiredService<IAgreementBillingService>().StartAsync(renewed.Created.ItemId));

        // Assert
        Assert.True(started.Succeeded, string.Join(" ", started.Errors));
        Assert.Equal(AgreementCollectionMode.Manual, (await kit.FindAsync(renewed.Created.ItemId)).CollectionMode);
        Assert.Empty(kit.Harness.ChargedCards);
    }

    [Fact]
    public async Task Suspended_AnUnpaidInvoice_IsChargedOnlyOnceItsDaysOffAreCredited()
    {
        // Arrange (300 for November, charged on the 23rd)
        await using var kit = await CreateAsync(_automaticInTenDays, DueInTenDays);
        kit.SetCard(true);
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        var invoice = Assert.Single(await kit.InvoicesAsync());

        // Act (off from 21 November to 10 December)
        kit.Now = new DateTime(2026, 11, 21, 9, 0, 0, DateTimeKind.Utc);
        await kit.ApplyAsync(agreement.ItemId, AgreementAction.Suspend);
        await kit.SyncAsync(agreement.ItemId);
        var whileOff = await kit.ChargedOnAsync(invoice.TransactionId);
        kit.Now = new DateTime(2026, 11, 24, 9, 0, 0, DateTimeKind.Utc);
        await kit.ChargeDueAsync();
        kit.Now = new DateTime(2026, 12, 11, 9, 0, 0, DateTimeKind.Utc);
        await kit.ApplyAsync(agreement.ItemId, AgreementAction.Resume);
        await kit.SyncAsync(agreement.ItemId);
        var note = Assert.Single(await kit.CreditNotesAsync(invoice.ItemId));
        var beforeTheCredit = kit.Harness.ChargedCards.Count;
        await kit.IssueCreditNoteAsync(note.ItemId);
        await kit.SyncAsync(agreement.ItemId);

        // Assert
        var paid = (await kit.InvoicesAsync()).Single(item => item.ItemId == invoice.ItemId);
        Assert.Null(whileOff);
        Assert.Equal((CreditNoteStatus.Draft, 100m), (note.Status, note.Totals.Total));
        Assert.Equal(0, beforeTheCredit);
        Assert.Equal(["card-1"], kit.Harness.ChargedCards);
        Assert.Equal((200m, 0m), (paid.AmountPaid, paid.AmountDue));
    }

    // Whoever has an agreement collected automatically has what it still owes charged too: what was issued by hand before.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SwitchedToAutomatic_AnInvoiceIssuedByHandBefore_IsChargedOnce(bool hasCard)
    {
        // Arrange
        await using var kit = await CreateAsync();
        kit.SetCard(hasCard);
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        var byHand = kit.Harness.ChargedCards.Count;

        // Act (as the one who takes an order starts it, after its activation issued the first invoice)
        await kit.RunAsync(services => services.GetRequiredService<IAgreementBillingService>().StartAsync(agreement.ItemId, new AgreementBillingStart { CollectionMode = AgreementCollectionMode.AutoPay }, TestContext.Current.CancellationToken));
        kit.SetCard(true);
        await kit.SyncAsync(agreement.ItemId);
        await kit.SyncAsync(agreement.ItemId);

        // Assert
        Assert.Equal(0, byHand);
        Assert.Equal(["card-1"], kit.Harness.ChargedCards);
        Assert.Equal(InvoiceSettlement.Paid, Assert.Single(await kit.InvoicesAsync()).Settlement);
    }

    // Left behind as a draft, then days on it are no longer due: it is issued without its charge, which is made afterwards.
    [Fact]
    public async Task ADraftIssuedWhileItWaitsForACredit_IsChargedOnceItIsCredited()
    {
        // Arrange
        await using var kit = await CreateAsync(_automatic);
        kit.SetCard(true);
        kit.Harness.FailNextTransaction = true;
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()], tell: false);
        await Assert.ThrowsAnyAsync<InvalidOperationException>(() => kit.RunAsync(services => services.GetRequiredService<IAgreementBillingService>().StartAsync(agreement.ItemId)));

        // Act (17 of 30 days no longer run)
        await kit.ChangeAsync(agreement.ItemId, item =>
        {
            item.Status = AgreementStatus.Canceled;
            item.CanceledUtc = kit.Now;
        });
        await kit.SyncAsync(agreement.ItemId);
        await kit.SyncAsync(agreement.ItemId);
        var invoice = Assert.Single(await kit.InvoicesAsync());
        var note = Assert.Single(await kit.CreditNotesAsync(invoice.ItemId));
        var before = kit.Harness.ChargedCards.Count;
        await kit.IssueCreditNoteAsync(note.ItemId);
        await kit.SyncAsync(agreement.ItemId);

        // Assert
        var paid = Assert.Single(await kit.InvoicesAsync());
        Assert.Equal((170m, 0), (note.Totals.Total, before));
        Assert.Equal(["card-1"], kit.Harness.ChargedCards);
        Assert.Equal((130m, 0m), (paid.AmountPaid, paid.AmountDue));
    }

    [Fact]
    public async Task AChargeThatCantBePutBack_IsTriedAgainOnTheNextRun()
    {
        // Arrange
        await using var kit = await CreateAsync(_automaticInTenDays, DueInTenDays);
        kit.SetCard(true);
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        var invoice = Assert.Single(await kit.InvoicesAsync());
        await kit.CollectAsync(agreement.ItemId, AgreementCollectionMode.Manual);

        // Act
        kit.RefuseSchedule = true;
        await kit.CollectAsync(agreement.ItemId, AgreementCollectionMode.AutoPay);
        var refused = await kit.ChargedOnAsync(invoice.TransactionId);
        kit.RefuseSchedule = false;
        await kit.SyncDueAsync();

        // Assert
        Assert.Null(refused);
        Assert.NotNull(await kit.ChargedOnAsync(invoice.TransactionId));
    }

    // Revised while days on it are to be credited: whole it would ask for too much, and the draft credit note names an
    // invoice that is void once the revision is issued.
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task ARevisionOfAnInvoiceWithACreditToCome_IsChargedOnlyOnceItIsCredited(bool isSuspended, bool isDraftedBefore)
    {
        // Arrange (300 for November, due on the 23rd)
        await using var kit = await CreateAsync(_automaticInTenDays, DueInTenDays);
        kit.SetCard(true);
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        var original = Assert.Single(await kit.InvoicesAsync());
        Invoice revision = null;

        if (isDraftedBefore)
        {
            revision = await OnInvoiceAsync(kit, commands => commands.ReviseAsync(original.ItemId, TestContext.Current.CancellationToken));
        }

        // Act (off from 14 November)
        kit.Now = new DateTime(2026, 11, 14, 9, 0, 0, DateTimeKind.Utc);
        await kit.ApplyAsync(agreement.ItemId, isSuspended ? AgreementAction.Suspend : AgreementAction.Cancel);
        await kit.SyncAsync(agreement.ItemId);
        revision ??= await OnInvoiceAsync(kit, commands => commands.ReviseAsync(original.ItemId, TestContext.Current.CancellationToken));
        var issued = await OnInvoiceAsync(kit, commands => commands.IssueAsync(revision.ItemId, TestContext.Current.CancellationToken));
        var atOnce = await kit.ChargedOnAsync(issued.TransactionId);
        await kit.SyncAsync(agreement.ItemId);

        if (isSuspended)
        {
            kit.Now = new DateTime(2026, 11, 21, 9, 0, 0, DateTimeKind.Utc);
            await kit.ApplyAsync(agreement.ItemId, AgreementAction.Resume);
        }

        await kit.SyncAsync(agreement.ItemId);
        var note = Assert.Single(await kit.CreditNotesAsync(revision.ItemId));
        var beforeTheCredit = await kit.ChargedOnAsync(issued.TransactionId);
        await kit.IssueCreditNoteAsync(note.ItemId);
        await kit.SyncAsync(agreement.ItemId);
        kit.Now = new DateTime(2026, 11, 25, 9, 0, 0, DateTimeKind.Utc);
        await kit.ChargeDueAsync();
        await kit.SyncAsync(agreement.ItemId);

        // Assert (7 days are credited, or the 16 after the day it is canceled)
        var paid = (await kit.InvoicesAsync()).Single(invoice => invoice.ItemId == revision.ItemId);
        var credit = isSuspended ? 70m : 160m;
        Assert.Null(atOnce);
        Assert.Null(beforeTheCredit);
        Assert.Empty(await kit.CreditNotesAsync(original.ItemId));
        Assert.Equal(credit, note.Totals.Total);
        Assert.Equal(["card-1"], kit.Harness.ChargedCards);
        Assert.Equal((300m - credit, 0m), (paid.AmountPaid, paid.AmountDue));
    }

    // The credit isn't what took the charge off, so it doesn't put it back.
    [Fact]
    public async Task ARevisionOfAnInvoiceWhoseChargeSomeoneTookOff_IsNotChargedOnceItIsCredited()
    {
        // Arrange (300 for November, due on the 23rd)
        await using var kit = await CreateAsync(_automaticInTenDays, DueInTenDays);
        kit.SetCard(true);
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        await kit.SyncAsync(agreement.ItemId);
        var original = Assert.Single(await kit.InvoicesAsync());
        var canceled = await kit.RunAsync(services => services.GetRequiredService<ISavedPaymentMethodChargeService>().CancelAsync(original.TransactionId, TestContext.Current.CancellationToken));
        Assert.True(canceled.Succeeded, string.Join(" ", canceled.Errors));
        await kit.SyncAsync(agreement.ItemId);
        var state = Assert.Single((await kit.FindAsync(agreement.ItemId)).Invoices).ChargeState;

        // Act (off from 14 to 21 November)
        kit.Now = new DateTime(2026, 11, 14, 9, 0, 0, DateTimeKind.Utc);
        await kit.ApplyAsync(agreement.ItemId, AgreementAction.Suspend);
        await kit.SyncAsync(agreement.ItemId);
        var revision = await OnInvoiceAsync(kit, commands => commands.ReviseAsync(original.ItemId, TestContext.Current.CancellationToken));
        await kit.SyncAsync(agreement.ItemId);
        var issued = await OnInvoiceAsync(kit, commands => commands.IssueAsync(revision.ItemId, TestContext.Current.CancellationToken));
        kit.Now = new DateTime(2026, 11, 21, 9, 0, 0, DateTimeKind.Utc);
        await kit.ApplyAsync(agreement.ItemId, AgreementAction.Resume);
        await kit.SyncAsync(agreement.ItemId);
        await kit.IssueCreditNoteAsync(Assert.Single(await kit.CreditNotesAsync(revision.ItemId)).ItemId);
        await kit.SyncAsync(agreement.ItemId);
        kit.Now = new DateTime(2026, 11, 25, 9, 0, 0, DateTimeKind.Utc);
        await kit.ChargeDueAsync();

        // Assert
        Assert.Equal(AgreementInvoiceChargeState.Left, state);
        Assert.Null(await kit.ChargedOnAsync(issued.TransactionId));
        Assert.Empty(kit.Harness.ChargedCards);
    }

    // Nothing is held: the revision would be charged as it is issued, or on the due date.
    [Theory]
    [InlineData(false, true, false)]
    [InlineData(false, false, false)]
    [InlineData(true, true, false)]
    [InlineData(true, false, false)]
    [InlineData(true, false, true)]
    [InlineData(false, false, true)]
    public async Task ARevisionOfAnInvoiceWhoseChargeSomeoneTookOff_IsNeverCharged(bool isDraftedBefore, bool isSeen, bool isRevisedAgain)
    {
        // Arrange (due on the 23rd)
        await using var kit = await CreateAsync(_automaticInTenDays, DueInTenDays);
        kit.SetCard(true);
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        await kit.SyncAsync(agreement.ItemId);
        var original = Assert.Single(await kit.InvoicesAsync());
        var revision = isDraftedBefore ? await ReviseAsync(original) : null;
        var canceled = await kit.RunAsync(services => services.GetRequiredService<ISavedPaymentMethodChargeService>().CancelAsync(original.TransactionId, TestContext.Current.CancellationToken));
        Assert.True(canceled.Succeeded, string.Join(" ", canceled.Errors));

        if (isSeen)
        {
            await kit.SyncAsync(agreement.ItemId);
        }

        // Act (issued before billing looks again)
        revision ??= await ReviseAsync(original);
        var refused = await kit.RunAsync(async services =>
        {
            var invoices = services.GetRequiredService<IInvoiceManager>();
            var draft = await invoices.FindByIdAsync(revision.ItemId, TestContext.Current.CancellationToken);
            draft.AutoCharge = true;

            return await invoices.ValidateAsync(draft, TestContext.Current.CancellationToken);
        });
        var issued = await OnInvoiceAsync(kit, commands => commands.IssueAsync(revision.ItemId, TestContext.Current.CancellationToken));

        if (isRevisedAgain)
        {
            issued = await ReviseAsync(issued);
            issued = await OnInvoiceAsync(kit, commands => commands.IssueAsync(issued.ItemId, TestContext.Current.CancellationToken));
        }

        await kit.SyncAsync(agreement.ItemId);
        kit.Now = new DateTime(2026, 11, 25, 9, 0, 0, DateTimeKind.Utc);
        await kit.ChargeDueAsync();
        await kit.SyncAsync(agreement.ItemId);
        await kit.ChargeDueAsync();

        // Assert
        Assert.Empty(kit.Harness.ChargedCards);
        Assert.Null(await kit.ChargedOnAsync(issued.TransactionId));
        Assert.Equal([nameof(Invoice.AutoCharge)], refused.Errors.SelectMany(error => error.MemberNames));

        Task<Invoice> ReviseAsync(Invoice invoice)
            => OnInvoiceAsync(kit, commands => commands.ReviseAsync(invoice.ItemId, TestContext.Current.CancellationToken));
    }

    // Whoever may manage agreements may give one another account, not have that account's card charged; and the one before
    // no longer is.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnotherAccount_StopsEveryCharge_UntilSomeoneChoosesAutomaticallyAgain(bool isOwnChoice)
    {
        // Arrange (both accounts have a card; what the first one owes is charged on the 23rd)
        await using var kit = await CreateAsync(_automaticInTenDays, DueInTenDays);
        kit.SetCard(true);
        kit.SetCard(true, account: "account-2");
        var agreement = await kit.CreateAgreementAsync(item =>
        {
            item.Additions = [Line()];

            if (isOwnChoice)
            {
                item.Put(new AgreementBillingTerms { CollectionMode = AgreementCollectionMode.AutoPay });
            }
        });
        var first = Assert.Single(await kit.InvoicesAsync());

        // Act
        await kit.ChangeAsync(agreement.ItemId, item => item.AccountId = "account-2");
        await kit.SyncAsync(agreement.ItemId);
        await kit.SyncAsync(agreement.ItemId);
        var record = await kit.FindAsync(agreement.ItemId);
        var changed = await kit.FindAgreementAsync(agreement.ItemId);
        kit.Now = new DateTime(2026, 11, 23, 9, 0, 0, DateTimeKind.Utc);
        await kit.ChargeDueAsync();
        kit.Now = new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc);
        await kit.SyncAsync(agreement.ItemId);
        kit.Now = new DateTime(2026, 12, 12, 9, 0, 0, DateTimeKind.Utc);
        await kit.ChargeDueAsync();
        var untilThen = kit.Harness.ChargedCards.Count;
        await kit.CollectAsync(agreement.ItemId, AgreementCollectionMode.AutoPay);
        await kit.SyncAsync(agreement.ItemId);

        // Assert (what the first account owes is collected by hand)
        Assert.Equal((AgreementCollectionMode.Manual, AgreementCollectionMode.Manual), (record.CollectionMode, record.DefaultCollectionMode));
        Assert.NotNull(record.AccountChangedUtc);
        Assert.Equal(isOwnChoice ? AgreementCollectionMode.Manual : null, changed.TryGet<AgreementBillingTerms>(out var terms) ? terms.CollectionMode : null);
        Assert.Equal(0, untilThen);
        Assert.Equal(["card-2"], kit.Harness.ChargedCards);
        Assert.Equal((InvoiceStatus.Open, InvoiceSettlement.Unpaid), (await kit.InvoicesAsync()).Where(invoice => invoice.ItemId == first.ItemId).Select(invoice => (invoice.Status, invoice.Settlement)).Single());
        Assert.Null(await kit.ChargedOnAsync(first.TransactionId));
        Assert.Null((await kit.FindAsync(agreement.ItemId)).AccountChangedUtc);
    }

    // The first account pays by hand, the second is charged, then a third gets the agreement.
    [Fact]
    public async Task AThirdAccount_LeavesNeitherOfTheTwoBeforeItCharged()
    {
        // Arrange
        await using var kit = await CreateAsync(_byHandInTenDays, DueInTenDays);
        kit.SetCard(true);
        kit.SetCard(true, account: "account-2");
        kit.SetCard(true, account: "account-3");
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        await kit.ChangeAsync(agreement.ItemId, item => item.AccountId = "account-2");
        await kit.SyncAsync(agreement.ItemId);
        await kit.CollectAsync(agreement.ItemId, AgreementCollectionMode.AutoPay);
        kit.Now = new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc);
        await kit.SyncAsync(agreement.ItemId);
        var second = (await kit.InvoicesAsync()).Single(invoice => invoice.BillTo.Party.Id == "account-2");
        var scheduled = await kit.ChargedOnAsync(second.TransactionId);

        // Act
        await kit.ChangeAsync(agreement.ItemId, item => item.AccountId = "account-3");
        await kit.SyncAsync(agreement.ItemId);
        await kit.SyncAsync(agreement.ItemId);
        kit.Now = new DateTime(2026, 12, 12, 9, 0, 0, DateTimeKind.Utc);
        await kit.ChargeDueAsync();
        await kit.SyncAsync(agreement.ItemId);
        var untilThen = kit.Harness.ChargedCards.Count;
        await kit.CollectAsync(agreement.ItemId, AgreementCollectionMode.AutoPay);
        kit.Now = new DateTime(2027, 1, 1, 9, 0, 0, DateTimeKind.Utc);
        await kit.SyncAsync(agreement.ItemId);
        kit.Now = new DateTime(2027, 1, 12, 9, 0, 0, DateTimeKind.Utc);
        await kit.ChargeDueAsync();
        await kit.SyncAsync(agreement.ItemId);

        // Assert
        Assert.NotNull(scheduled);
        Assert.Equal(0, untilThen);
        Assert.Equal(["card-3"], kit.Harness.ChargedCards);
        Assert.Equal(
            [("account-1", InvoiceSettlement.Unpaid), ("account-2", InvoiceSettlement.Unpaid), ("account-3", InvoiceSettlement.Paid)],
            (await kit.InvoicesAsync()).Select(invoice => (invoice.BillTo.Party.Id, invoice.Settlement)).Order());
    }

    [Fact]
    public async Task BackToTheAccountBefore_AndAutomatically_ChargesItForItsOwnInvoicesOnly()
    {
        // Arrange (each has an invoice of a month, both past due)
        await using var kit = await CreateAsync(_automaticInTenDays, DueInTenDays);
        kit.SetCard(true);
        kit.SetCard(true, account: "account-2");
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        await kit.ChangeAsync(agreement.ItemId, item => item.AccountId = "account-2");
        await kit.SyncAsync(agreement.ItemId);
        kit.Now = new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc);
        await kit.SyncAsync(agreement.ItemId);
        kit.Now = new DateTime(2026, 12, 12, 9, 0, 0, DateTimeKind.Utc);

        // Act
        await kit.ChangeAsync(agreement.ItemId, item => item.AccountId = AccountId);
        await kit.SyncAsync(agreement.ItemId);
        await kit.ChargeDueAsync();
        var untilThen = kit.Harness.ChargedCards.Count;
        await kit.CollectAsync(agreement.ItemId, AgreementCollectionMode.AutoPay);
        await kit.SyncAsync(agreement.ItemId);

        // Assert
        Assert.Equal(0, untilThen);
        Assert.Equal(["card-1"], kit.Harness.ChargedCards);
        Assert.Equal(
            [("account-1", InvoiceSettlement.Paid), ("account-2", InvoiceSettlement.Unpaid)],
            (await kit.InvoicesAsync()).Select(invoice => (invoice.BillTo.Party.Id, invoice.Settlement)).Order());
    }

    // A revision takes the charge of the invoice it replaces along, whoever it bills.
    [Theory]
    [InlineData(false, false, true)]
    [InlineData(false, true, true)]
    [InlineData(false, true, false)]
    [InlineData(true, false, true)]
    public async Task ARevisionThatBillsAnotherAccount_IsNotCharged(bool isReaddressed, bool isDraftedBefore, bool isChosenAgain)
    {
        // Arrange (the account before's invoice while the new one is charged automatically, or one sent to a third party)
        await using var kit = await CreateAsync(_automatic);
        kit.SetCard(false);
        kit.SetCard(true, account: "account-2");
        kit.SetCard(true, account: "account-3");
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        var original = Assert.Single(await kit.InvoicesAsync());
        var revision = isDraftedBefore ? await ReviseAsync() : null;

        if (!isReaddressed)
        {
            await kit.ChangeAsync(agreement.ItemId, item =>
            {
                item.AccountId = "account-2";

                if (isChosenAgain)
                {
                    item.Put(new AgreementBillingTerms { CollectionMode = AgreementCollectionMode.AutoPay });
                }
            });
            await kit.SyncAsync(agreement.ItemId);
            kit.SetCard(true);
        }

        // Act
        revision ??= await ReviseAsync();

        if (isReaddressed)
        {
            await kit.RunAsync(async services =>
            {
                var invoices = services.GetRequiredService<IInvoiceManager>();
                var draft = await invoices.FindByIdAsync(revision.ItemId, TestContext.Current.CancellationToken);
                draft.BillTo.Party = new PartyRef(PartyKinds.Account, "account-3");
                await invoices.UpdateAsync(draft, cancellationToken: TestContext.Current.CancellationToken);

                return true;
            });
        }

        var issued = await OnInvoiceAsync(kit, commands => commands.IssueAsync(revision.ItemId, TestContext.Current.CancellationToken));
        var atOnce = await kit.ChargedOnAsync(issued.TransactionId);
        await kit.SyncAsync(agreement.ItemId);
        await kit.SyncAsync(agreement.ItemId);
        await kit.ChargeDueAsync();

        // Assert
        Assert.Equal(isReaddressed ? "account-3" : AccountId, issued.BillTo.Party.Id);
        Assert.False(issued.AutoCharge);
        Assert.Null(atOnce);
        Assert.Null(await kit.ChargedOnAsync(issued.TransactionId));
        Assert.Empty(kit.Harness.ChargedCards);

        Task<Invoice> ReviseAsync()
            => OnInvoiceAsync(kit, commands => commands.ReviseAsync(original.ItemId, TestContext.Current.CancellationToken));
    }

    // A recipe that brings another account, with or without saying how it is collected.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnImportOfAnotherAccount_IsAutomatic_OnlyWhenItSaysSo(bool saysSo)
    {
        // Arrange
        await using var kit = await CreateAsync();
        kit.SetCard(true);
        kit.SetCard(true, account: "account-2");
        var agreement = await kit.CreateAgreementAsync(item =>
        {
            item.Status = AgreementStatus.Draft;
            item.Additions = [Line()];
            item.Put(new AgreementBillingTerms { CollectionMode = AgreementCollectionMode.AutoPay });
        });
        var data = new JsonObject { [nameof(Agreement.AccountId)] = "account-2" };

        if (saysSo)
        {
            data[nameof(Agreement.Properties)] = new JsonObject { [nameof(AgreementBillingTerms)] = new JsonObject { [nameof(AgreementBillingTerms.CollectionMode)] = nameof(AgreementCollectionMode.AutoPay) } };
        }

        // Act
        await kit.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IAgreementManager>();
            await manager.UpdateAsync(await manager.FindByIdAsync(agreement.ItemId, TestContext.Current.CancellationToken), data, TestContext.Current.CancellationToken);

            return true;
        });
        await kit.ApplyAsync(agreement.ItemId, AgreementAction.Activate);
        await kit.TellAsync();

        // Assert
        Assert.Equal("account-2", Assert.Single(await kit.InvoicesAsync()).BillTo.Party.Id);
        Assert.Equal(saysSo ? ["card-2"] : [], kit.Harness.ChargedCards);
    }

    // Automatically was chosen for the account the draft had; whoever may only manage agreements then gave it another.
    [Fact]
    public async Task ADraftGivenToAnotherAccount_IsNotCharged()
    {
        // Arrange
        await using var kit = await CreateAsync();
        kit.SetCard(true);
        kit.SetCard(true, account: "account-2");
        var agreement = await kit.CreateAgreementAsync(item =>
        {
            item.Status = AgreementStatus.Draft;
            item.Additions = [Line()];
            item.Put(new AgreementBillingTerms { CollectionMode = AgreementCollectionMode.AutoPay });
        });

        // Act
        await kit.ChangeAsync(agreement.ItemId, item => item.AccountId = "account-2");
        await kit.ApplyAsync(agreement.ItemId, AgreementAction.Activate);
        await kit.TellAsync();
        await kit.SyncAsync(agreement.ItemId);

        // Assert
        var record = await kit.FindAsync(agreement.ItemId);
        Assert.Equal(AgreementCollectionMode.Manual, record.CollectionMode);
        Assert.NotNull(record.AccountChangedUtc);
        Assert.Equal("account-2", Assert.Single(await kit.InvoicesAsync()).BillTo.Party.Id);
        Assert.Empty(kit.Harness.ChargedCards);
    }

    // Chosen for the account in the same save, by an import or by someone who may.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnotherAccountAndAutomatically_InOneSave_IsCharged(bool isRenewal)
    {
        // Arrange (the first account has no card, so what it owes stays open)
        await using var kit = await CreateAsync(_automatic);
        kit.SetCard(true, account: "account-2");
        var agreement = await kit.CreateAgreementAsync(item =>
        {
            item.EndDate = new DateOnly(2026, 11, 30);
            item.Additions = [Line()];
            item.Put(new AgreementBillingTerms { CollectionMode = AgreementCollectionMode.AutoPay });
        });
        var id = agreement.ItemId;

        if (isRenewal)
        {
            id = (await kit.RunAsync(services => services.GetRequiredService<IAgreementRenewalService>().RenewAsync(agreement.ItemId, cancellationToken: TestContext.Current.CancellationToken))).Created.ItemId;
        }

        // Act
        await kit.ChangeAsync(id, item =>
        {
            item.AccountId = "account-2";
            item.EndDate = new DateOnly(2027, 11, 30);
            item.Put(new AgreementBillingTerms { CollectionMode = AgreementCollectionMode.AutoPay });
        });
        await kit.TellAsync();
        kit.Now = new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc);
        await kit.SyncAsync(id);

        // Assert
        var record = await kit.FindAsync(id);
        Assert.Equal((AgreementCollectionMode.AutoPay, null), (record.CollectionMode, record.AccountChangedUtc));
        Assert.Equal(["card-2"], kit.Harness.ChargedCards);
    }

    // Terms written before the account was kept with them: it was the one the agreement had until this save.
    [Fact]
    public async Task AnotherAccount_OfTermsThatDontSayForWhom_IsCollectedByHand()
    {
        // Arrange
        await using var kit = await CreateAsync();
        kit.SetCard(true, account: "account-2");
        var agreement = await kit.CreateAgreementAsync(item =>
        {
            item.Additions = [Line()];
            item.Put(new AgreementBillingTerms { CollectionMode = AgreementCollectionMode.AutoPay });
        });
        await kit.RunAsync(async services =>
        {
            var store = services.GetRequiredService<AgreementStore>();
            var stored = await store.FindByIdAsync(agreement.ItemId, TestContext.Current.CancellationToken);
            Assert.True(stored.TryGet<AgreementBillingTerms>(out var old));
            old.CollectionAccountId = null;
            stored.Put(old);
            await store.UpdateShapeAsync(stored, TestContext.Current.CancellationToken);

            return true;
        });

        // Act
        await kit.ChangeAsync(agreement.ItemId, item => item.AccountId = "account-2");
        kit.Now = new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc);
        await kit.SyncAsync(agreement.ItemId);

        // Assert
        Assert.True((await kit.FindAgreementAsync(agreement.ItemId)).TryGet<AgreementBillingTerms>(out var terms));
        Assert.Equal((AgreementCollectionMode.Manual, AccountId), (terms.CollectionMode, terms.CollectionAccountId));
        Assert.Equal(AgreementCollectionMode.Manual, (await kit.FindAsync(agreement.ItemId)).CollectionMode);
        Assert.Equal(2, (await kit.InvoicesAsync()).Count);
        Assert.Empty(kit.Harness.ChargedCards);
    }

    // The customer disputes it, or arranged to pay later: someone paused its reminders.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnInvoiceWithPausedReminders_IsChargedOnlyOnceTheyAreResumed(bool wasScheduled)
    {
        // Arrange (by hand from the start, or its charge was taken off)
        await using var kit = await CreateAsync(wasScheduled ? _automaticInTenDays : _byHandInTenDays, DueInTenDays);
        kit.SetCard(true);
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        var invoice = Assert.Single(await kit.InvoicesAsync());

        if (wasScheduled)
        {
            await kit.CollectAsync(agreement.ItemId, AgreementCollectionMode.Manual);
        }

        await PauseAsync(true);

        // Act
        kit.Now = new DateTime(2026, 11, 24, 9, 0, 0, DateTimeKind.Utc);
        await kit.CollectAsync(agreement.ItemId, AgreementCollectionMode.AutoPay);
        await kit.SyncDueAsync();
        await kit.ChargeDueAsync();
        var whilePaused = (Charged: kit.Harness.ChargedCards.Count, On: await kit.ChargedOnAsync(invoice.TransactionId));
        await PauseAsync(false);
        await kit.SyncDueAsync();
        await kit.SyncDueAsync();

        // Assert
        Assert.Equal((0, null), whilePaused);
        Assert.Equal(["card-1"], kit.Harness.ChargedCards);
        Assert.Equal(InvoiceSettlement.Paid, Assert.Single(await kit.InvoicesAsync()).Settlement);

        async Task PauseAsync(bool isPaused)
        {
            var result = await kit.Harness.OnLedgerAsync(ledger => ledger.SetRemindersPausedAsync(invoice.TransactionId, isPaused, TestContext.Current.CancellationToken));
            Assert.True(result.Succeeded, string.Join(" ", result.Errors));
        }
    }

    [Fact]
    public async Task APartWithPausedReminders_LeavesTheOtherPartsCharged()
    {
        // Arrange (100 due on 1 December, which the customer disputes, and 200 on the 20th, both charged automatically)
        await using var kit = await CreateAsync();
        kit.SetCard(true);
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        var parts = await SplitAsync(kit, Assert.Single(await kit.InvoicesAsync()).ItemId);
        await kit.RunAsync(services => services.GetRequiredService<ISavedPaymentMethodChargeService>().ScheduleAsync(parts[0], null, new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc), TestContext.Current.CancellationToken));
        await kit.CollectAsync(agreement.ItemId, AgreementCollectionMode.Manual);
        await kit.Harness.OnLedgerAsync(ledger => ledger.SetRemindersPausedAsync(parts[0], true, TestContext.Current.CancellationToken));

        // Act
        await kit.CollectAsync(agreement.ItemId, AgreementCollectionMode.AutoPay);
        await kit.SyncDueAsync();
        var paused = (First: await kit.ChargedOnAsync(parts[0]), Second: await kit.ChargedOnAsync(parts[1]));
        await kit.Harness.OnLedgerAsync(ledger => ledger.SetRemindersPausedAsync(parts[0], false, TestContext.Current.CancellationToken));
        await kit.SyncDueAsync();

        // Assert
        Assert.Null(paused.First);
        Assert.NotNull(paused.Second);
        Assert.NotNull(await kit.ChargedOnAsync(parts[0]));
        Assert.Equal(paused.Second, await kit.ChargedOnAsync(parts[1]));
        Assert.Empty(kit.Harness.ChargedCards);
    }

    // Its plan may run before billing has looked at the change.
    [Fact]
    public async Task AnotherAccount_IsNotChargedByAPlanThatRunsFirst()
    {
        // Arrange
        await using var kit = await CreateAsync(_automatic);
        kit.SetCard(true);
        kit.SetCard(true, account: "account-2");
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        var plan = await kit.PlanOfAsync(agreement.ItemId);

        // Act
        kit.Now = new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc);
        await kit.ChangeAsync(agreement.ItemId, item => item.AccountId = "account-2");
        await kit.RunAsync(services => services.GetRequiredService<IRecurringPlanService>().RunAsync(plan.ItemId, kit.Today));
        await kit.SyncAsync(agreement.ItemId);

        // Assert
        Assert.Equal(2, (await kit.InvoicesAsync()).Count);
        Assert.Equal(["card-1"], kit.Harness.ChargedCards);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ARenewalForAnotherAccount_IsCollectedByHand(bool isOwnChoice)
    {
        // Arrange (renewed, and given to another account before its billing starts)
        await using var kit = await CreateAsync(_automatic);
        kit.SetCard(true);
        kit.SetCard(true, account: "account-2");
        var agreement = await kit.CreateAgreementAsync(item =>
        {
            item.EndDate = new DateOnly(2026, 11, 30);
            item.Additions = [Line()];

            if (isOwnChoice)
            {
                item.Put(new AgreementBillingTerms { CollectionMode = AgreementCollectionMode.AutoPay });
            }
        });
        var renewed = await kit.RunAsync(services => services.GetRequiredService<IAgreementRenewalService>().RenewAsync(agreement.ItemId, cancellationToken: TestContext.Current.CancellationToken));
        await kit.ChangeAsync(renewed.Created.ItemId, item => item.AccountId = "account-2");

        // Act
        await kit.TellAsync();
        kit.Now = new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc);
        await kit.SyncAsync(renewed.Created.ItemId);

        // Assert
        var record = await kit.FindAsync(renewed.Created.ItemId);
        Assert.Equal((AgreementCollectionMode.Manual, AgreementCollectionMode.Manual), (record.CollectionMode, record.DefaultCollectionMode));
        Assert.NotNull(record.AccountChangedUtc);
        Assert.Equal(isOwnChoice ? AgreementCollectionMode.Manual : null, (await kit.FindAgreementAsync(renewed.Created.ItemId)).TryGet<AgreementBillingTerms>(out var terms) ? terms.CollectionMode : null);
        Assert.Equal(2, (await kit.InvoicesAsync()).Count);
        Assert.Equal(["card-1"], kit.Harness.ChargedCards);
    }

    // An invoice the account before owes by hand isn't charged because its successor agreed to it.
    [Fact]
    public async Task AnotherAccountCollectedAutomatically_LeavesWhatTheOneBeforeOwesByHand()
    {
        // Arrange
        await using var kit = await CreateAsync();
        kit.SetCard(true);
        kit.SetCard(true, account: "account-2");
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);

        // Act
        await kit.ChangeAsync(agreement.ItemId, item => item.AccountId = "account-2");
        await kit.SyncAsync(agreement.ItemId);
        await kit.CollectAsync(agreement.ItemId, AgreementCollectionMode.AutoPay);
        await kit.SyncAsync(agreement.ItemId);

        // Assert
        Assert.Empty(kit.Harness.ChargedCards);
        Assert.Equal(InvoiceSettlement.Unpaid, Assert.Single(await kit.InvoicesAsync()).Settlement);
    }

    private static async Task<Invoice> OnInvoiceAsync(AgreementBillingKit kit, Func<IInvoiceCommandService, Task<InvoiceCommandResult>> command)
    {
        var result = await kit.Harness.RunAsync(command);

        Assert.True(result.Succeeded, string.Join(" ", result.Errors));

        return result.Invoice;
    }

    // As an installment plan splits it: 100 on 1 December and 200 on 20 December, the second charged automatically.
    internal static Task<List<string>> SplitAsync(AgreementBillingKit kit, string invoiceId)
        => kit.RunAsync(async services =>
        {
            var transactions = services.GetRequiredService<ITransactionManager>();
            var invoices = services.GetRequiredService<IInvoiceStore>();
            var invoice = await invoices.FindByIdAsync(invoiceId, TestContext.Current.CancellationToken);
            var whole = await transactions.FindByIdAsync(invoice.TransactionId, TestContext.Current.CancellationToken);
            var ids = new List<string>();

            foreach (var (number, amount, day) in new[] { (1, 100m, new DateOnly(2026, 12, 1)), (2, 200m, new DateOnly(2026, 12, 20)) })
            {
                var part = await transactions.NewAsync(cancellationToken: TestContext.Current.CancellationToken);
                part.Title = $"Payment {number}";
                part.OwnerId = whole.OwnerId;
                part.OwnerKind = whole.OwnerKind;
                part.ReferenceType = "InstallmentPlan";
                part.ReferenceId = "plan-1";
                part.ParentReferenceType = whole.ReferenceType;
                part.ParentReferenceId = whole.ReferenceId;
                part.Currency = whole.Currency;
                part.Amount = amount;
                part.TotalAmount = amount;
                part.Status = TransactionStatus.Outstanding;
                part.SetPayer(whole.GetPayer());
                part.DueUtc = day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
                await transactions.CreateAsync(part, TestContext.Current.CancellationToken);
                invoice.Schedule.Add(new InvoiceInstallment { Number = number, DueDate = day, Amount = amount, IssuedAmount = amount, TransactionId = part.ItemId });
                ids.Add(part.ItemId);
            }

            // An invoice with a plan owes what its payments owe.
            invoice.InstallmentPlanId = "plan-1";
            whole.Status = TransactionStatus.Canceled;
            whole.AutoCharge = null;
            await transactions.UpdateAsync(whole, null, TestContext.Current.CancellationToken);
            await invoices.UpdateAsync(invoice, TestContext.Current.CancellationToken);
            await services.GetRequiredService<ISession>().SaveChangesAsync(TestContext.Current.CancellationToken);
            var scheduled = await services.GetRequiredService<ISavedPaymentMethodChargeService>().ScheduleAsync(ids[1], null, new DateTime(2026, 12, 20, 0, 0, 0, DateTimeKind.Utc), TestContext.Current.CancellationToken);

            Assert.True(scheduled.Succeeded, string.Join(" ", scheduled.Errors));

            return ids;
        });
}
