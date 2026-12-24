using CrestApps.OrchardCore.Customers.Core.Services;
using CrestApps.OrchardCore.Customers.Models;
using CrestApps.OrchardCore.Customers.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Transactions;
using CrestApps.OrchardCore.Transactions.Core.Services;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Email;
using OrchardCore.Infrastructure;
using OrchardCore.Notifications;
using OrchardCore.Notifications.Models;
using OrchardCore.Users.Models;
using OrchardCore.Users.Services;

namespace CrestApps.OrchardCore.Tests.Transactions;

/// <summary>
/// A notice about an account's payment that had nobody to go to is told to staff: one payment issue and one note on the
/// transaction, however many notices follow.
/// </summary>
public sealed class UnreachablePayerReporterTests
{
    private const string BuyerId = "buyer-1";
    private const string BillingUserId = "admin-1";

    private static readonly DateTime _now = new(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc);
    private static readonly PartyRef _acme = new(PartyKinds.Account, "acme");

    private readonly List<PaymentIssue> _issues = [];
    private readonly List<MailMessage> _emails = [];
    private readonly List<string> _notified = [];
    private readonly HashSet<string> _users = [BillingUserId];
    private readonly TestClock _clock = new(_now);

    private string[] _billingUserIds = [];
    private bool _canRecord = true;
    private bool _emailWorks = true;

    [Fact]
    public async Task Reminders_WithNobodyToSendThemTo_AreReportedOnce()
    {
        // Arrange: a work order's debt, which an account without billing contacts owes.
        var transaction = CreateTransaction();
        using var services = CreateServices(transaction);
        var reminders = services.GetRequiredService<ITransactionReminderService>();

        // Act
        var first = await reminders.SendReminderAsync(transaction, TestContext.Current.CancellationToken);
        _clock.UtcNow = _now.AddHours(1);
        var second = await reminders.SendReminderAsync(transaction, TestContext.Current.CancellationToken);
        var invoice = await reminders.SendInvoiceAsync(transaction, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((false, false, false), (first, second, invoice));

        var issue = Assert.Single(_issues);
        Assert.Equal((PaymentIssueKinds.PayerNotTold, TransactionsConstants.ReferenceTypes.Transaction, "tx-1", 100m, "USD"), (issue.Kind, issue.ReferenceType, issue.ReferenceId, issue.Amount, issue.Currency));
        Assert.Contains("the account has no billing contact", issue.Message, StringComparison.Ordinal);
        Assert.Contains("the account has no billing contact", Assert.Single(transaction.Events).Message, StringComparison.Ordinal);
        Assert.Equal(_now, transaction.PayerNotToldUtc);
        Assert.Equal(0, transaction.ReminderCount);
    }

    [Fact]
    public async Task AnUpcomingCharge_WithNobodyToTell_IsReported()
    {
        // Arrange
        var transaction = CreateTransaction();
        transaction.DueUtc = _now.AddDays(3);
        transaction.AutoCollection = new TransactionAutoCollection { ProviderKey = "Stripe" };
        using var services = CreateServices(transaction);

        // Act
        var told = await services.GetRequiredService<ITransactionReminderService>().SendUpcomingReminderAsync(transaction, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(told);
        Assert.Single(_issues);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AReceipt_OfAnAccountsDebtWithoutABuyer_GoesToItsBillingContacts_OrIsReported(bool hasContacts)
    {
        // Arrange
        _billingUserIds = hasContacts ? [BillingUserId] : [];
        var transaction = CreateTransaction();
        using var services = CreateServices(transaction);
        var handler = services.GetRequiredService<PaymentReceiptTransactionPaymentHandler>();
        var payment = TransactionPaymentHandlerExtensions.CreatePaymentEvent(_now, 100m, TransactionsConstants.SettlementMethods.Offline, "Paid by check.");

        // Act
        await handler.PaymentRecordedAsync(new TransactionPaymentRecordedContext(transaction, payment), TestContext.Current.CancellationToken);
        await handler.PaymentRecordedAsync(new TransactionPaymentRecordedContext(transaction, payment), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(hasContacts ? [BillingUserId, BillingUserId] : Array.Empty<string>(), _notified);
        Assert.Equal(hasContacts ? 0 : 1, _issues.Count);
    }

    [Theory]
    [InlineData("a billing contact")]
    [InlineData("a buyer with a user account")]
    [InlineData("a buyer with an e-mail address")]
    [InlineData("another payer than an account")]
    public async Task ReportAsync_WhenSomeoneCouldBeTold_DoesNothing(string because)
    {
        // Arrange: the notice failed for another reason, such as the e-mail service.
        var transaction = CreateTransaction();

        switch (because)
        {
            case "a billing contact":
                _billingUserIds = [BillingUserId];
                break;

            case "a buyer with a user account":
                transaction.OwnerId = BuyerId;
                transaction.OwnerKind = CustomerOwnerKind.Authenticated;
                _users.Add(BuyerId);
                break;

            case "a buyer with an e-mail address":
                transaction.GuestContactEmail = "lee@contoso.example";
                break;

            default:
                transaction.SetPayer(new PartyRef(PartyKinds.Contact, "contact-1"));
                break;
        }

        using var services = CreateServices(transaction);

        // Act
        var reported = await services.GetRequiredService<IUnreachablePayerReporter>().ReportAsync(transaction, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(reported);
        Assert.Empty(_issues);
        Assert.Empty(transaction.Events);
        Assert.Null(transaction.PayerNotToldUtc);
    }

    [Fact]
    public async Task AReminderThatTheEmailServiceRefused_IsNotReported()
    {
        // Arrange
        _emailWorks = false;
        var transaction = CreateTransaction();
        transaction.GuestContactEmail = "lee@contoso.example";
        using var services = CreateServices(transaction);

        // Act
        var delivered = await services.GetRequiredService<ITransactionReminderService>().SendReminderAsync(transaction, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(delivered);
        Assert.Single(_emails);
        Assert.Empty(_issues);
    }

    [Fact]
    public async Task ReportAsync_WhenTheBuyersUserWasDeleted_Reports()
    {
        // Arrange
        var transaction = CreateTransaction();
        transaction.OwnerId = BuyerId;
        transaction.OwnerKind = CustomerOwnerKind.Authenticated;
        using var services = CreateServices(transaction);

        // Act
        var reported = await services.GetRequiredService<IUnreachablePayerReporter>().ReportAsync(transaction, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(reported);
        Assert.Single(_issues);
    }

    [Fact]
    public async Task ReportAsync_WhenTheIssueCannotBeRecorded_TriesAgainNextTime()
    {
        // Arrange
        _canRecord = false;
        var transaction = CreateTransaction();
        using var services = CreateServices(transaction);
        var reporter = services.GetRequiredService<IUnreachablePayerReporter>();

        // Act
        var first = await reporter.ReportAsync(transaction, TestContext.Current.CancellationToken);
        _canRecord = true;
        var second = await reporter.ReportAsync(transaction, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((false, true), (first, second));
        Assert.Single(_issues);
        Assert.Single(transaction.Events);
    }

    private static Transaction CreateTransaction()
    {
        var transaction = new Transaction
        {
            ItemId = "tx-1",
            Title = "Work order WO-00002",
            OwnerId = "wo-2",
            OwnerKind = CustomerOwnerKind.Guest,
            Currency = "USD",
            Amount = 100m,
            TotalAmount = 100m,
            Status = TransactionStatus.Outstanding,
            CreatedUtc = _now.AddDays(-40),
        };

        transaction.SetPayer(_acme);

        return transaction;
    }

    private ServiceProvider CreateServices(Transaction transaction)
    {
        var members = new Mock<IPartyMemberSource>();
        members.SetupGet(source => source.Kind).Returns(PartyKinds.Account);
        members.Setup(source => source.GetMemberUserIdsAsync(_acme, PartyAccess.Billing, It.IsAny<CancellationToken>())).ReturnsAsync(() => _billingUserIds);

        var recorder = new Mock<IPaymentIssueRecorder>();
        recorder
            .Setup(issues => issues.RecordAsync(It.IsAny<PaymentIssue>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((PaymentIssue issue, CancellationToken _) =>
            {
                if (_canRecord)
                {
                    _issues.Add(issue);
                }

                return _canRecord;
            });

        var users = new Mock<IUserService>();
        users.Setup(service => service.GetUserByUniqueIdAsync(It.IsAny<string>())).ReturnsAsync((string id) => _users.Contains(id) ? new User { UserId = id } : null);

        var email = new Mock<IEmailService>();
        email
            .Setup(service => service.SendAsync(It.IsAny<MailMessage>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback((MailMessage message, string _, CancellationToken _) => _emails.Add(message))
            .ReturnsAsync(() => _emailWorks ? Result.Success() : Result.Failed());

        var notifications = new Mock<INotificationService>();
        notifications
            .Setup(service => service.SendAsync(It.IsAny<object>(), It.IsAny<INotificationMessage>(), It.IsAny<CancellationToken>()))
            .Callback((object user, INotificationMessage _, CancellationToken _) => _notified.Add(((User)user).UserId))
            .ReturnsAsync(new NotificationSendResult { SuccessfulCount = 1 });

        var manager = TransactionManagerFactory.Create(new FakeTransactionStore(transaction));

        return new ServiceCollection()
            .AddSingleton(recorder.Object)
            .AddSingleton(email.Object)
            .AddSingleton<ITransactionManager>(manager)
            .AddSingleton<IPartyMembershipService>(new PartyMembershipService([members.Object]))
            .AddSingleton<ICustomerContactResolver>(new DefaultCustomerContactResolver(users.Object))
            .AddSingleton<ICustomerOwnerNotifier>(provider => TestCustomerOwnerNotifier.Create(notifications.Object, users.Object, services: provider))
            .AddSingleton<IUnreachablePayerReporter>(provider => new DefaultUnreachablePayerReporter(
                manager,
                provider,
                _clock,
                new PassThroughStringLocalizer<DefaultUnreachablePayerReporter>()))
            .AddSingleton<ITransactionReminderService>(provider => new DefaultTransactionReminderService(
                provider.GetRequiredService<ICustomerOwnerNotifier>(),
                provider,
                _clock,
                null,
                NullLogger<DefaultTransactionReminderService>.Instance,
                new PassThroughStringLocalizer<DefaultTransactionReminderService>()))
            .AddSingleton(provider => new PaymentReceiptTransactionPaymentHandler(
                PaymentReceiptTests.CreateBuilder(),
                ReceiptRenderers.CreateHtmlRenderer(),
                manager,
                provider.GetRequiredService<ICustomerOwnerNotifier>(),
                provider,
                _clock,
                NullLogger<PaymentReceiptTransactionPaymentHandler>.Instance,
                new PassThroughStringLocalizer<PaymentReceiptTransactionPaymentHandler>()))
            .BuildServiceProvider();
    }
}
