using CrestApps.Core;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Agreements.Invoicing;
using CrestApps.OrchardCore.Agreements.Invoicing.Drivers;
using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Invoicing.Services;
using CrestApps.OrchardCore.Agreements.Invoicing.ViewModels;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.DisplayManagement.Notify;
using static CrestApps.OrchardCore.Tests.Agreements.Billing.AgreementBillingKit;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Agreements.Billing;

/// <summary>
/// A charge that is scheduled already is looked at once more when it is made: it waits while reminders are paused, at any
/// level, and while the agreement no longer has it charged, though billing hasn't looked at the agreement since.
/// </summary>
public sealed class AgreementChargeHoldTests
{
    private static readonly AgreementBillingSettings _automatic = new() { DefaultCollectionMode = AgreementCollectionMode.AutoPay };
    private static readonly AgreementBillingSettings _automaticInTenDays = new() { DefaultCollectionMode = AgreementCollectionMode.AutoPay, PaymentTermId = "ten-days" };

    [Theory]
    [InlineData("invoice")]
    [InlineData("transaction")]
    [InlineData("party")]
    public async Task PausedReminders_HoldAChargeThatIsScheduled_UntilTheyAreResumed(string level)
    {
        // Arrange (November's 300 are charged on the 23rd)
        await using var kit = await CreateAsync(_automaticInTenDays, services =>
        {
            DueInTenDays(services);
            HaveAnAddress(services);
            AddPage(services);
        });
        kit.SetCard(true);
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        var invoice = Assert.Single(await kit.InvoicesAsync());
        await PauseAsync(kit, invoice, level, true);

        // Act (billing doesn't run in between; then it does)
        kit.Now = new DateTime(2026, 11, 23, 9, 0, 0, DateTimeKind.Utc);
        await kit.ChargeDueAsync();
        await kit.SyncDueAsync();
        kit.Now = kit.Now.AddHours(2);
        await kit.ChargeDueAsync();
        var charge = (await kit.Harness.FindTransactionAsync(invoice.TransactionId)).AutoCharge;
        var whilePaused = kit.Harness.ChargedCards.Count;
        var listed = await PausedOnTheCardAsync(kit, agreement.ItemId);
        await PauseAsync(kit, invoice, level, false);
        kit.Now = kit.Now.AddHours(1);
        await kit.ChargeDueAsync();
        await kit.SyncDueAsync();
        await kit.ChargeDueAsync();

        // Assert (it waited: nothing failed and no retry is used up. The customer gets the invoice, once, when it isn't charged)
        Assert.Equal(0, whilePaused);
        Assert.Equal((0, null), (charge.Attempts, charge.LastFailure));
        Assert.Equal([invoice.ItemId], listed);
        Assert.Equal(new DateTime(2026, 11, 23, 9, 0, 0, DateTimeKind.Utc), Assert.Single(await kit.InvoicesAsync()).SentUtc);
        Assert.Single(kit.Harness.Observed, told => told.StartsWith("Sent", StringComparison.Ordinal));
        Assert.Empty(kit.Issues);
        Assert.Equal(["card-1"], kit.Harness.ChargedCards);
        Assert.Equal(InvoiceSettlement.Paid, Assert.Single(await kit.InvoicesAsync()).Settlement);
        Assert.Empty(await PausedOnTheCardAsync(kit, agreement.ItemId));
    }

    [Fact]
    public async Task AnInvoiceDueAtOnce_ForACustomerWhoseRemindersArePaused_IsSentAndNotCharged()
    {
        // Arrange
        await using var kit = await CreateAsync(_automatic, HaveAnAddress);
        kit.SetCard(true);
        await PauseAsync(kit, null, "party", true);

        // Act
        await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        var invoice = Assert.Single(await kit.InvoicesAsync());
        var whilePaused = (Charged: kit.Harness.ChargedCards.Count, invoice.SentUtc, IsScheduled: await kit.ChargedOnAsync(invoice.TransactionId) is not null);
        await PauseAsync(kit, null, "party", false);
        kit.Now = kit.Now.AddHours(1);
        await kit.ChargeDueAsync();

        // Assert
        Assert.Equal((0, (DateTime?)Start, true), whilePaused);
        Assert.Equal(["card-1"], kit.Harness.ChargedCards);
    }

    // The charge of an installment plan's payment goes the same way.
    [Fact]
    public async Task APartOfAPaymentSchedule_WaitsWhileTheCustomersRemindersArePaused()
    {
        // Arrange
        await using var kit = await CreateAsync();
        kit.SetCard(true);
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        await AgreementCollectionTests.SplitAsync(kit, Assert.Single(await kit.InvoicesAsync()).ItemId);
        await kit.CollectAsync(agreement.ItemId, AgreementCollectionMode.AutoPay);
        await PauseAsync(kit, null, "party", true);

        // Act
        kit.Now = new DateTime(2026, 12, 20, 9, 0, 0, DateTimeKind.Utc);
        await kit.ChargeDueAsync();
        var whilePaused = kit.Harness.ChargedCards.Count;
        await PauseAsync(kit, null, "party", false);
        kit.Now = kit.Now.AddHours(1);
        await kit.ChargeDueAsync();

        // Assert
        Assert.Equal(0, whilePaused);
        Assert.NotEmpty(kit.Harness.ChargedCards);
        Assert.All(kit.Harness.ChargedCards, card => Assert.Equal("card-1", card));
    }

    // The mail server was down, or the site stopped before it was sent. Billing sends it later, once.
    [Theory]
    [InlineData("the mail server was down")]
    [InlineData("the site stopped")]
    public async Task AnInvoiceThatCouldntBeSentWhileRemindersArePaused_IsSentLater_Once(string reason)
    {
        // Arrange
        await using var kit = await CreateAsync(_automaticInTenDays, services =>
        {
            DueInTenDays(services);
            HaveAnAddress(services);

            if (reason == "the site stopped")
            {
                // Nobody heard that the charge waits.
                services.Remove(services.Single(descriptor => descriptor.ImplementationType == typeof(AgreementChargesHandler)));
            }
        });
        kit.SetCard(true);
        await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        await PauseAsync(kit, null, "party", true);
        kit.Harness.CanSendEmail = reason != "the mail server was down";

        // Act
        kit.Now = new DateTime(2026, 11, 23, 9, 0, 0, DateTimeKind.Utc);
        await kit.ChargeDueAsync();
        kit.Harness.CanSendEmail = true;
        await RunHourlyAsync(kit, hours: 30);

        // Assert
        Assert.NotNull(Assert.Single(await kit.InvoicesAsync()).SentUtc);
        Assert.Single(kit.Harness.Observed, told => told.StartsWith("Sent", StringComparison.Ordinal));
        Assert.Empty(kit.Harness.ChargedCards);
    }

    // It isn't tried forever, nor on every run; without an address, one try is what tells staff.
    [Theory]
    [InlineData(true, 6)]
    [InlineData(false, 1)]
    public async Task AnInvoiceThatCantBeSent_IsTriedAFewTimes_OrOnceWithoutAnAddress(bool hasAddress, int expected)
    {
        // Arrange
        var sends = new List<DateTime>();
        AgreementBillingKit made = null;
        await using var kit = made = await CreateAsync(_automaticInTenDays, services =>
        {
            DueInTenDays(services);

            if (hasAddress)
            {
                HaveAnAddress(services);
            }

            var sender = new Mock<IInvoiceSender>();
            sender
                .Setup(service => service.SendAsync(It.IsAny<InvoiceSendRequest>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(() =>
                {
                    sends.Add(made.Now);
                    var refused = new InvoiceSendResult();
                    refused.Errors.Add("The mail server is down.");

                    return refused;
                });
            services.AddSingleton(sender.Object);
        });
        kit.SetCard(true);
        await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        await PauseAsync(kit, null, "party", true);

        // Act
        kit.Now = new DateTime(2026, 11, 23, 9, 0, 0, DateTimeKind.Utc);
        await kit.ChargeDueAsync();
        await RunHourlyAsync(kit, hours: 24 * 7);

        // Assert (ever further apart)
        Assert.Equal(expected, sends.Count);
        var pauses = sends.Zip(sends.Skip(1), (one, next) => next - one).ToList();
        Assert.Equal(pauses.Order(), pauses);
        Assert.All(pauses, pause => Assert.True(pause >= TimeSpan.FromHours(1), $"{pause} is too soon."));
    }

    // Such as one whose document can't be made. The others are sent all the same.
    [Fact]
    public async Task AnInvoiceWhoseSendingFails_DoesntKeepTheOthersFromBeingSent()
    {
        // Arrange
        var sends = new List<string>();
        await using var kit = await CreateAsync(new AgreementBillingSettings { DefaultCollectionMode = AgreementCollectionMode.Manual, SendInvoices = true }, services =>
        {
            HaveAnAddress(services);

            var sender = new Mock<IInvoiceSender>();
            sender
                .Setup(service => service.SendAsync(It.IsAny<InvoiceSendRequest>(), It.IsAny<CancellationToken>()))
                .Callback<InvoiceSendRequest, CancellationToken>((request, _) => sends.Add(request.InvoiceId))
                .ThrowsAsync(new InvalidOperationException("The document can't be made."));
            services.AddSingleton(sender.Object);
        });

        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        sends.Clear();

        // Act (November's is due again, together with the ones since)
        kit.Now = new DateTime(2027, 1, 2, 9, 0, 0, DateTimeKind.Utc);
        await kit.SyncAsync(agreement.ItemId);

        // Assert
        var invoices = await kit.InvoicesAsync();
        Assert.True(invoices.Count > 1, "Only one invoice was made.");
        Assert.Equal(invoices.Select(invoice => invoice.ItemId).Order(StringComparer.Ordinal), sends.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));
    }

    // It asks for money that is on its way: the payment clears, or falls through and the customer has to know.
    [Theory]
    [InlineData("reminders are paused")]
    [InlineData("a stopped charge is put back")]
    [InlineData("it is collected by hand")]
    public async Task AnInvoiceWithAPaymentInFlight_IsSentOnlyOnceThatFallsThrough(string reason)
    {
        // Arrange
        string inFlight = null;
        var settings = new AgreementBillingSettings
        {
            DefaultCollectionMode = reason == "a stopped charge is put back" ? AgreementCollectionMode.Manual : AgreementCollectionMode.AutoPay,
            PaymentTermId = "ten-days",
            SendInvoices = reason == "it is collected by hand",
        };
        await using var kit = await CreateAsync(settings, services =>
        {
            DueInTenDays(services);
            HaveAnAddress(services);
            var payments = new Mock<IPaymentsInFlight>();
            payments
                .Setup(service => service.FindAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((string id, CancellationToken _) => id == inFlight ? new PaymentAttempt { ItemId = "attempt-1" } : null);
            services.AddSingleton(payments.Object);
        });
        kit.SetCard(true);
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        var invoice = Assert.Single(await kit.InvoicesAsync());
        inFlight = invoice.TransactionId;
        kit.Now = new DateTime(2026, 11, 23, 9, 0, 0, DateTimeKind.Utc);

        // Act
        if (reason == "it is collected by hand")
        {
            await kit.CollectAsync(agreement.ItemId, AgreementCollectionMode.Manual);
        }
        else
        {
            await PauseAsync(kit, null, "party", true);
            await kit.CollectAsync(agreement.ItemId, AgreementCollectionMode.AutoPay);
        }

        await kit.ChargeDueAsync();
        await RunHourlyAsync(kit, hours: 48);
        var whileInFlight = Assert.Single(await kit.InvoicesAsync()).SentUtc;
        inFlight = null;
        await RunHourlyAsync(kit, hours: 1);

        // Assert
        Assert.Null(whileInFlight);
        Assert.Equal(kit.Now, Assert.Single(await kit.InvoicesAsync()).SentUtc);
        Assert.Single(kit.Harness.Observed, told => told.StartsWith("Sent", StringComparison.Ordinal));
    }

    // Another part of its payment schedule: the invoice asks for all of them.
    [Fact]
    public async Task AnInvoiceWithAnotherPartInFlight_WaitsToo()
    {
        // Arrange
        string inFlight = null;
        await using var kit = await CreateAsync(configure: services =>
        {
            HaveAnAddress(services);
            var payments = new Mock<IPaymentsInFlight>();
            payments
                .Setup(service => service.FindAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((string id, CancellationToken _) => id == inFlight ? new PaymentAttempt { ItemId = "attempt-1" } : null);
            services.AddSingleton(payments.Object);
        });
        kit.SetCard(true);
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        var invoiceId = Assert.Single(await kit.InvoicesAsync()).ItemId;
        var parts = await AgreementCollectionTests.SplitAsync(kit, invoiceId);
        inFlight = parts[0];
        await kit.CollectAsync(agreement.ItemId, AgreementCollectionMode.AutoPay);
        await PauseAsync(kit, null, "party", true);

        // Act (the second part falls due)
        kit.Now = new DateTime(2026, 12, 20, 9, 0, 0, DateTimeKind.Utc);
        await kit.ChargeDueAsync();
        await kit.SyncDueAsync();
        var whileInFlight = (await kit.Harness.FindInvoiceAsync(invoiceId)).SentUtc;
        inFlight = null;
        await RunHourlyAsync(kit, hours: 1);

        // Assert
        Assert.Null(whileInFlight);
        Assert.Equal(kit.Now, (await kit.Harness.FindInvoiceAsync(invoiceId)).SentUtc);
    }

    // A bank takes days to settle a debit: a customer whose payment is on its way isn't told to be late, or suspended.
    [Fact]
    public async Task AnInvoiceWithAPaymentInFlight_IsOverdueOnlyOnceThatFallsThrough()
    {
        // Arrange (due on issue)
        string inFlight = null;
        await using var kit = await CreateAsync(configure: services => PayInFlight(services, () => inFlight));
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        inFlight = Assert.Single(await kit.InvoicesAsync()).TransactionId;
        kit.Now = kit.Now.AddDays(3);

        // Act
        await kit.SyncDueAsync();
        var whileInFlight = (await kit.FindAsync(agreement.ItemId)).OverdueSinceUtc;
        inFlight = null;
        await kit.SyncDueAsync();

        // Assert
        Assert.Null(whileInFlight);
        Assert.NotNull((await kit.FindAsync(agreement.ItemId)).OverdueSinceUtc);
        Assert.Equal(["Overdue"], kit.Told.Where(told => told is "Overdue" or "Current"));
    }

    // The page of the agreement asks for itself, so it is right before the next run too.
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task ThePage_ShowsAnInvoiceAsOverdueOnlyWithoutAPaymentInFlight(bool isInFlight, bool isOverdue)
    {
        // Arrange (due on issue)
        string inFlight = null;
        await using var kit = await CreateAsync(configure: services =>
        {
            PayInFlight(services, () => inFlight);
            AddPage(services);
        });
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        inFlight = isInFlight ? Assert.Single(await kit.InvoicesAsync()).TransactionId : null;
        kit.Now = kit.Now.AddDays(3);

        // Act
        var card = await CardAsync(kit, agreement.ItemId);

        // Assert
        Assert.Equal(isOverdue, card.IsOverdue);
    }

    // The payment can still be returned, so a suspended customer isn't let back in for having sent one.
    [Fact]
    public async Task AnOverdueInvoice_StaysOverdueWhileItsPaymentIsInFlight()
    {
        // Arrange (due on issue)
        string inFlight = null;
        await using var kit = await CreateAsync(configure: services => PayInFlight(services, () => inFlight));
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        kit.Now = kit.Now.AddDays(3);
        await kit.SyncDueAsync();

        // Act
        inFlight = Assert.Single(await kit.InvoicesAsync()).TransactionId;
        await kit.SyncDueAsync();

        // Assert
        Assert.NotNull((await kit.FindAsync(agreement.ItemId)).OverdueSinceUtc);
        Assert.Equal(["Overdue"], kit.Told.Where(told => told is "Overdue" or "Current"));
    }

    // As on the ledger: a transaction with a payment in flight isn't late, whatever the amount, and no other payment is taken
    // for it meanwhile. What is left is late as soon as that payment clears, so small payments put nothing off for long.
    [Fact]
    public async Task AnInvoicePaidInPart_IsOverdueForTheRestOnceThatPaymentClears()
    {
        // Arrange (due on issue)
        string inFlight = null;
        await using var kit = await CreateAsync(configure: services => PayInFlight(services, () => inFlight));
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        var transactionId = Assert.Single(await kit.InvoicesAsync()).TransactionId;
        inFlight = transactionId;
        kit.Now = kit.Now.AddDays(3);
        await kit.SyncDueAsync();
        var whileInFlight = (await kit.FindAsync(agreement.ItemId)).OverdueSinceUtc;

        // Act
        var paid = await kit.Harness.OnLedgerAsync(ledger => ledger.RecordPaymentAsync(transactionId, new TransactionPaymentRequest { Amount = 1m }, TestContext.Current.CancellationToken));
        inFlight = null;
        await kit.SyncDueAsync();

        // Assert
        Assert.True(paid.Succeeded, string.Join(" ", paid.Errors));
        Assert.Null(whileInFlight);
        Assert.NotNull((await kit.FindAsync(agreement.ItemId)).OverdueSinceUtc);
    }

    // Each part of a payment schedule is owed on its own.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnInvoiceInParts_IsOverdueWhileAPartHasNoPaymentInFlight(bool isOtherPartPaid)
    {
        // Arrange (two invoices, whose transactions stand for the parts of the first)
        string inFlight = null;
        await using var kit = await CreateAsync(configure: services => PayInFlight(services, () => inFlight));
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        var invoice = Assert.Single(await kit.InvoicesAsync());
        await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        var other = (await kit.InvoicesAsync()).Single(item => item.ItemId != invoice.ItemId).TransactionId;
        await kit.RunAsync(async services =>
        {
            var invoices = services.GetRequiredService<IInvoiceManager>();
            var saved = await invoices.FindByIdAsync(invoice.ItemId, TestContext.Current.CancellationToken);
            saved.Schedule = [new InvoiceInstallment { TransactionId = invoice.TransactionId }, new InvoiceInstallment { TransactionId = other }];
            await invoices.UpdateAsync(saved, cancellationToken: TestContext.Current.CancellationToken);

            return true;
        });

        if (isOtherPartPaid)
        {
            var paid = await kit.Harness.OnLedgerAsync(ledger => ledger.RecordPaymentAsync(other, new TransactionPaymentRequest { Amount = 300m }, TestContext.Current.CancellationToken));
            Assert.True(paid.Succeeded, string.Join(" ", paid.Errors));
        }

        inFlight = invoice.TransactionId;
        kit.Now = kit.Now.AddDays(3);

        // Act
        await kit.SyncDueAsync();

        // Assert
        Assert.Equal(!isOtherPartPaid, (await kit.FindAsync(agreement.ItemId)).OverdueSinceUtc.HasValue);
    }

    private static void PayInFlight(IServiceCollection services, Func<string> transactionId)
    {
        var payments = new Mock<IPaymentsInFlight>();
        payments
            .Setup(service => service.FindAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string id, CancellationToken _) => id == transactionId() ? new PaymentAttempt { ItemId = "attempt-1" } : null);
        services.AddSingleton(payments.Object);
    }

    private static async Task RunHourlyAsync(AgreementBillingKit kit, int hours)
    {
        for (var hour = 0; hour < hours; hour++)
        {
            kit.Now = kit.Now.AddHours(1);
            await kit.SyncDueAsync();
        }
    }

    // Drafted for the account before, and left behind when the site stopped. Issued once the agreement is charged automatically
    // again, it is that account's to pay by hand, so it gets it. One that staff issued meanwhile is theirs to send.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ADraftLeftForTheAccountBefore_IsSentWhenBillingIssuesIt(bool isIssuedByStaff)
    {
        // Arrange
        await using var kit = await CreateAsync(new AgreementBillingSettings { DefaultCollectionMode = AgreementCollectionMode.Manual, SendInvoices = true }, HaveAnAddress);
        kit.SetCard(true);
        kit.SetCard(true, account: "account-2");
        kit.Harness.FailNextTransaction = true;
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()], tell: false);
        await Assert.ThrowsAnyAsync<InvalidOperationException>(() => kit.RunAsync(services => services.GetRequiredService<IAgreementBillingService>().StartAsync(agreement.ItemId)));
        var left = Assert.Single(await kit.InvoicesAsync());

        if (isIssuedByStaff)
        {
            var result = await kit.RunAsync(services => services.GetRequiredService<IInvoiceCommandService>().IssueAsync(left.ItemId, TestContext.Current.CancellationToken));
            Assert.True(result.Succeeded, string.Join(" ", result.Errors));
        }

        // Act
        await kit.ChangeAsync(agreement.ItemId, item =>
        {
            item.AccountId = "account-2";
            item.Put(new AgreementBillingTerms { CollectionMode = AgreementCollectionMode.AutoPay });
        });
        await kit.SyncAsync(agreement.ItemId);
        await kit.SyncAsync(agreement.ItemId);

        // Assert
        var invoice = Assert.Single(await kit.InvoicesAsync());
        Assert.Equal((InvoiceStatus.Draft, InvoiceStatus.Open, AccountId), (left.Status, invoice.Status, invoice.BillTo.Party.Id));
        Assert.Equal(AgreementCollectionMode.AutoPay, (await kit.FindAsync(agreement.ItemId)).CollectionMode);
        Assert.Equal(isIssuedByStaff ? null : kit.Now, invoice.SentUtc);
        Assert.Equal(isIssuedByStaff ? 0 : 1, kit.Harness.Observed.Count(told => told.StartsWith("Sent", StringComparison.Ordinal)));
        Assert.Empty(kit.Harness.ChargedCards);
    }

    // Where an account's invoices are sent; without it none is.
    // The site stops between issuing it and writing down that it was issued: the next run finds an open invoice.
    [Fact]
    public async Task ADraftLeftForTheAccountBefore_IsStillSent_WhenTheSiteStopsRightAfterItIsIssued()
    {
        // Arrange
        using var stop = new CancellationTokenSource();
        await using var kit = await CreateAsync(new AgreementBillingSettings { DefaultCollectionMode = AgreementCollectionMode.Manual, SendInvoices = true }, services =>
        {
            HaveAnAddress(services);
            services.AddSingleton<IInvoiceObserver>(new StopOnceIssued(stop));
        });
        kit.SetCard(true, account: "account-2");
        kit.Harness.FailNextTransaction = true;
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()], tell: false);
        await Assert.ThrowsAnyAsync<InvalidOperationException>(() => kit.RunAsync(services => services.GetRequiredService<IAgreementBillingService>().StartAsync(agreement.ItemId)));
        await kit.ChangeAsync(agreement.ItemId, item =>
        {
            item.AccountId = "account-2";
            item.Put(new AgreementBillingTerms { CollectionMode = AgreementCollectionMode.AutoPay });
        });

        // Act
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => kit.RunAsync(services => services.GetRequiredService<IAgreementBillingService>().SyncAsync(agreement.ItemId, stop.Token)));
        var left = Assert.Single(await kit.InvoicesAsync());
        var isHandled = (await kit.FindAsync(agreement.ItemId)).Invoices[0].IsHandled;
        await kit.SyncAsync(agreement.ItemId);
        await kit.SyncAsync(agreement.ItemId);

        // Assert
        var invoice = Assert.Single(await kit.InvoicesAsync());
        Assert.Equal((InvoiceStatus.Open, null, false), (left.Status, left.SentUtc, isHandled));
        Assert.Equal((AccountId, kit.Now), (invoice.BillTo.Party.Id, invoice.SentUtc));
        Assert.Single(kit.Harness.Observed, told => told.StartsWith("Sent", StringComparison.Ordinal));
        Assert.Empty(kit.Harness.ChargedCards);
    }

    private sealed class StopOnceIssued : IInvoiceObserver
    {
        private readonly CancellationTokenSource _stop;

        public StopOnceIssued(CancellationTokenSource stop)
        {
            _stop = stop;
        }

        public Task IssuedAsync(Invoice invoice, CancellationToken cancellationToken = default)
            => _stop.CancelAsync();
    }

    private static void HaveAnAddress(IServiceCollection services)
    {
        var profiles = new Mock<IPartyBillingProfileService>();
        profiles
            .Setup(service => service.GetAsync(It.IsAny<PartyRef>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new PartyBillingProfile { Contact = new ContactInfo { Name = "Fabrikam Ltd.", Email = "ap@fabrikam.example" } });
        services.AddSingleton(profiles.Object);
    }

    // Billing takes these charges off when it looks at the agreement, which may be an hour after the charge falls due.
    [Theory]
    [InlineData("by hand")]
    [InlineData("another account")]
    [InlineData("suspended")]
    [InlineData("deleted")]
    public async Task WhatNoLongerMayBeCharged_IsNot_ThoughBillingHasntLookedYet(string change)
    {
        // Arrange
        await using var kit = await CreateAsync(_automaticInTenDays, services =>
        {
            DueInTenDays(services);
            HaveAnAddress(services);
        });
        kit.SetCard(true);
        kit.SetCard(true, account: "account-2");
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        kit.Now = new DateTime(2026, 11, 23, 9, 0, 0, DateTimeKind.Utc);

        switch (change)
        {
            case "by hand":
                await kit.ChangeAsync(agreement.ItemId, item => item.Put(new AgreementBillingTerms { CollectionMode = AgreementCollectionMode.Manual }));
                break;
            case "another account":
                await kit.ChangeAsync(agreement.ItemId, item => item.AccountId = "account-2");
                break;
            case "suspended":
                await kit.ApplyAsync(agreement.ItemId, AgreementAction.Suspend);
                break;
            default:
                await kit.RunAsync(async services =>
                {
                    var manager = services.GetRequiredService<IAgreementManager>();

                    return await manager.DeleteAsync(await manager.FindByIdAsync(agreement.ItemId, TestContext.Current.CancellationToken), TestContext.Current.CancellationToken);
                });
                break;
        }

        // Act
        await kit.ChargeDueAsync();

        // Assert
        Assert.Empty(kit.Harness.ChargedCards);
        Assert.Empty(kit.Issues);

        // What asks for days that are to be credited isn't sent either, nor what billing hasn't settled yet.
        Assert.Null(Assert.Single(await kit.InvoicesAsync()).SentUtc);
    }

    // Someone who has an invoice charged, of an agreement that is collected by hand, is told why it can't be.
    [Theory]
    [InlineData(AgreementCollectionMode.Manual, false)]
    [InlineData(AgreementCollectionMode.AutoPay, true)]
    public async Task HavingADraftCharged_OfAnAgreementCollectedByHand_IsRefusedWithTheReason(AgreementCollectionMode mode, bool expected)
    {
        // Arrange (it waited for approval, and was sent back)
        await using var kit = await CreateAsync(new AgreementBillingSettings { DefaultCollectionMode = mode });
        await kit.SetApprovalAsync(100m);
        kit.SetCard(true);
        await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        var invoice = Assert.Single(await kit.InvoicesAsync());

        if (invoice.Status == InvoiceStatus.PendingApproval)
        {
            await kit.RunAsync(services => services.GetRequiredService<IInvoiceCommandService>().RejectAsync(invoice.ItemId, "approver", "Not yet", TestContext.Current.CancellationToken));
        }

        // Act
        var result = await kit.RunAsync(async services =>
        {
            var invoices = services.GetRequiredService<IInvoiceManager>();
            var draft = await invoices.FindByIdAsync(invoice.ItemId, TestContext.Current.CancellationToken);
            draft.AutoCharge = true;

            return await invoices.ValidateAsync(draft, TestContext.Current.CancellationToken);
        });

        // Assert
        Assert.Equal(expected, result.Succeeded);
        Assert.Equal(expected ? [] : [nameof(Invoice.AutoCharge)], result.Errors.SelectMany(error => error.MemberNames));
    }

    // The card promises a charge once reminders are resumed only where there will be one.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ARevisionWithPausedReminders_IsOnTheCardOnlyWhenItIsToBeCharged(bool isCharged)
    {
        // Arrange (due on the 23rd)
        await using var kit = await CreateAsync(_automaticInTenDays, services =>
        {
            DueInTenDays(services);
            HaveAnAddress(services);
            AddPage(services);
        });
        kit.SetCard(true);
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        await kit.SyncAsync(agreement.ItemId);
        var original = Assert.Single(await kit.InvoicesAsync());

        if (!isCharged)
        {
            await kit.RunAsync(services => services.GetRequiredService<ISavedPaymentMethodChargeService>().CancelAsync(original.TransactionId, TestContext.Current.CancellationToken));
            await kit.SyncAsync(agreement.ItemId);
        }

        await kit.Harness.RunAsync(commands => commands.ReviseAsync(original.ItemId, TestContext.Current.CancellationToken));
        var id = (await kit.InvoicesAsync()).Single(item => item.RevisionOfId == original.ItemId).ItemId;
        await kit.Harness.RunAsync(commands => commands.IssueAsync(id, TestContext.Current.CancellationToken));
        await kit.SyncAsync(agreement.ItemId);

        // Act
        await PauseAsync(kit, await kit.Harness.FindInvoiceAsync(id), "transaction", true);

        // Assert
        Assert.Equal(isCharged ? [id] : [], await PausedOnTheCardAsync(kit, agreement.ItemId));
    }

    // Other modules' charges go as they did, whatever is paused.
    [Fact]
    public async Task AnInvoiceThatBillsNoAgreement_IsChargedAsBefore()
    {
        // Arrange
        await using var kit = await CreateAsync(_automaticInTenDays, DueInTenDays);
        kit.SetCard(true);
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line()]);
        var invoice = Assert.Single(await kit.InvoicesAsync());
        await PauseAsync(kit, invoice, "transaction", true);
        await kit.RunAsync(async services =>
        {
            var invoices = services.GetRequiredService<IInvoiceStore>();
            var other = await invoices.FindByIdAsync(invoice.ItemId, TestContext.Current.CancellationToken);

            foreach (var line in other.Lines)
            {
                (line.SourceType, line.SourceId) = (null, null);
            }

            await invoices.UpdateAsync(other, TestContext.Current.CancellationToken);

            return true;
        });

        // Act
        kit.Now = new DateTime(2026, 11, 23, 9, 0, 0, DateTimeKind.Utc);
        await kit.ChargeDueAsync();

        // Assert
        Assert.NotNull(agreement);
        Assert.Equal(["card-1"], kit.Harness.ChargedCards);
    }

    private static Task PauseAsync(AgreementBillingKit kit, Invoice invoice, string level, bool isPaused)
        => level switch
        {
            "party" => kit.RunAsync(async services =>
            {
                await services.GetRequiredService<IPartyCollectionSettingsService>().SaveAsync(new PartyRef(PartyKinds.Account, AccountId), isPaused, lateFeesExempt: false, TestContext.Current.CancellationToken);

                return true;
            }),
            "transaction" => kit.Harness.OnLedgerAsync(ledger => ledger.SetRemindersPausedAsync(invoice.TransactionId, isPaused, TestContext.Current.CancellationToken)),
            _ => kit.RunAsync(async services =>
            {
                var invoices = services.GetRequiredService<IInvoiceStore>();
                var stored = await invoices.FindByIdAsync(invoice.ItemId, TestContext.Current.CancellationToken);
                stored.RemindersPaused = isPaused;
                await invoices.UpdateAsync(stored, TestContext.Current.CancellationToken);
                await services.GetRequiredService<ISession>().SaveChangesAsync(TestContext.Current.CancellationToken);

                return true;
            }),
        };

    private static async Task<List<string>> PausedOnTheCardAsync(AgreementBillingKit kit, string agreementId)
        => [.. (await CardAsync(kit, agreementId)).PausedInvoices.Select(invoice => invoice.ItemId)];

    private static Task<AgreementBillingStatusViewModel> CardAsync(AgreementBillingKit kit, string agreementId)
        => kit.RunAsync(async services =>
        {
            var model = new AgreementBillingStatusViewModel();
            await ActivatorUtilities.CreateInstance<AgreementBillingDisplayDriver>(services).FillAsync(
                model,
                await services.GetRequiredService<IAgreementManager>().FindByIdAsync(agreementId, TestContext.Current.CancellationToken),
                await services.GetRequiredService<IAgreementBillingService>().FindAsync(agreementId, TestContext.Current.CancellationToken));

            return model;
        });

    private static void AddPage(IServiceCollection services)
    {
        services.AddSingleton<INotifier>(new RecordingNotifier());
        services.AddSingleton(typeof(IHtmlLocalizer<>), typeof(PassThroughHtmlLocalizer<>));
        services.AddSingleton(Mock.Of<IAuthorizationService>());
    }
}
