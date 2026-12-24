using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Customers.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Transactions.Core;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using CrestApps.OrchardCore.Transactions.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Notifications;
using OrchardCore.Users.Models;
using OrchardCore.Users.Services;
using Xunit;

namespace CrestApps.OrchardCore.Tests.Transactions;

/// <summary>
/// A customer is told a payment is coming due before it does, once, and a payment that will be charged to a saved
/// card says which card and when, so a charge is never a surprise.
/// </summary>
public sealed class UpcomingPaymentReminderTests
{
    private static readonly DateTime _now = new(2027, 5, 1, 9, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(2, null, true)]
    [InlineData(3, null, true)]
    [InlineData(4, null, false)]
    [InlineData(-1, null, false)]
    [InlineData(2, 1, false)]
    public void IsUpcomingReminderDue_SendsOnceInsideTheWindow(int dueInDays, int? sentDaysAgo, bool expected)
    {
        // Arrange
        var transaction = new Transaction
        {
            Status = TransactionStatus.Pending,
            TotalAmount = 50m,
            DueUtc = _now.AddDays(dueInDays),
            UpcomingReminderSentUtc = sentDaysAgo.HasValue ? _now.AddDays(-sentDaysAgo.Value) : null,
        };

        // Act
        var due = TransactionReminderBackgroundTask.IsUpcomingReminderDue(transaction, new TransactionReminderSettings { UpcomingReminderDays = 3 }, _now);

        // Assert
        Assert.Equal(expected, due);
    }

    [Fact]
    public void IsUpcomingReminderDue_WhenTurnedOff_SendsNothing()
        => Assert.False(TransactionReminderBackgroundTask.IsUpcomingReminderDue(
            new Transaction { TotalAmount = 50m, DueUtc = _now.AddDays(1) },
            new TransactionReminderSettings { UpcomingReminderDays = 0 },
            _now));

    [Fact]
    public async Task SendUpcomingReminderAsync_ForAnAutomaticCharge_NamesTheCardAndRecordsIt()
    {
        // Arrange
        INotificationMessage sent = null;
        var service = CreateService(message => sent = message);
        var transaction = new Transaction
        {
            ItemId = "tx-1",
            Title = "Kitchen remodel — payment 2 of 6",
            OwnerId = "customer-1",
            Currency = "USD",
            TotalAmount = 150m,
            Status = TransactionStatus.Pending,
            DueUtc = _now.AddDays(3),
            AutoCollection = new TransactionAutoCollection { ProviderKey = "Stripe", PaymentMethodDescription = "Visa •••• 4242" },
        };

        // Act
        var result = await service.SendUpcomingReminderAsync(transaction, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result);
        Assert.Contains("Visa •••• 4242", sent.TextBody, StringComparison.Ordinal);
        Assert.Contains("USD 150.00", sent.TextBody, StringComparison.Ordinal);
        Assert.Equal(_now, transaction.UpcomingReminderSentUtc);
        Assert.Equal(0, transaction.ReminderCount);
        Assert.Contains(transaction.Events, evt => evt.Type == TransactionEventType.ReminderSent);
    }

    [Theory]
    [InlineData(true, "Visa •••• 1881")]
    [InlineData(false, "no payment method on file")]
    public async Task SendUpcomingReminderAsync_ForAChargeOfTheDefault_NamesTheOneItIsNow_OrSaysThereIsNone(bool keepsOne, string expected)
    {
        // Arrange: another card was the default when the charge was scheduled.
        var owner = new PartyRef(PartyKinds.User, "customer-1");
        var cards = new Mock<ISavedPaymentMethodStore>();
        cards
            .Setup(store => store.GetDefaultAsync(owner, It.IsAny<CancellationToken>()))
            .ReturnsAsync(keepsOne ? new CustomerPaymentMethod { ItemId = "card-2", Owner = owner, PaymentMethod = new SavedPaymentMethod { ProviderKey = "Stripe", Brand = "Visa", Last4 = "1881" } } : null);

        INotificationMessage sent = null;
        var service = CreateService(message => sent = message, cards.Object);
        var transaction = new Transaction
        {
            ItemId = "tx-1",
            Title = "Invoice INV-7",
            OwnerId = "customer-1",
            Currency = "USD",
            TotalAmount = 150m,
            Status = TransactionStatus.Outstanding,
            DueUtc = _now.AddDays(3),
            AutoCharge = new TransactionAutoCharge { NextAttemptUtc = _now.AddDays(3) },
            AutoCollection = new TransactionAutoCollection { ProviderKey = "Stripe", PaymentMethodDescription = "Visa •••• 4242" },
        };

        // Act
        await service.SendUpcomingReminderAsync(transaction, TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains(expected, sent.TextBody, StringComparison.Ordinal);
        Assert.DoesNotContain("4242", sent.TextBody, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SendUpcomingReminderAsync_WhenAnAccountPays_TellsTheBuyerAndItsBillingContacts_AndNamesItsCardOnlyToThem(bool managesBilling)
    {
        // Arrange
        var cards = new Mock<ISavedPaymentMethodStore>();
        cards
            .Setup(store => store.GetDefaultAsync(_acme, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CustomerPaymentMethod { ItemId = "acme-card", Owner = _acme, PaymentMethod = new SavedPaymentMethod { ProviderKey = "Stripe", Brand = "Visa", Last4 = "1881" } });

        var sent = new List<(string UserId, INotificationMessage Message)>();
        var service = CreateService(sent, cards.Object, managesBilling ? ["admin-1", "customer-1"] : ["admin-1"]);
        var transaction = AccountTransaction();
        transaction.AutoCharge = new TransactionAutoCharge { NextAttemptUtc = _now.AddDays(3) };
        transaction.AutoCollection = new TransactionAutoCollection { ProviderKey = "Stripe", PaymentMethodDescription = "Visa •••• 1881" };

        // Act
        var result = await service.SendUpcomingReminderAsync(transaction, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result);
        Assert.Equal(["admin-1", "customer-1"], sent.Select(item => item.UserId).Order());
        Assert.All(sent, item =>
        {
            var mayKnow = managesBilling || item.UserId == "admin-1";
            Assert.Equal(mayKnow, item.Message.TextBody.Contains("1881", StringComparison.Ordinal));
            Assert.Equal(mayKnow, item.Message.Summary.Contains("1881", StringComparison.Ordinal));
            Assert.Contains("USD 150.00", item.Message.TextBody, StringComparison.Ordinal);
        });
    }

    [Theory]
    [InlineData("reminder")]
    [InlineData("upcoming")]
    [InlineData("nothing to charge")]
    [InlineData("invoice")]
    public async Task ANoticeThatAsksForAnAccountsPayment_GoesToItsBillingContacts_OrTheBuyerWhenItHasNone(string notice)
    {
        // Arrange
        var toContacts = new List<(string UserId, INotificationMessage Message)>();
        var toBuyer = new List<(string UserId, INotificationMessage Message)>();

        // Act
        await SendAsync(CreateService(toContacts, Mock.Of<ISavedPaymentMethodStore>(), ["admin-1", "admin-2"]));
        await SendAsync(CreateService(toBuyer, Mock.Of<ISavedPaymentMethodStore>(), []));

        // Assert
        Assert.Equal(["admin-1", "admin-2"], toContacts.Select(item => item.UserId));
        Assert.Equal(["customer-1"], toBuyer.Select(item => item.UserId));

        async Task SendAsync(DefaultTransactionReminderService service)
        {
            var transaction = AccountTransaction();

            if (notice == "nothing to charge")
            {
                transaction.AutoCharge = new TransactionAutoCharge { NextAttemptUtc = _now.AddDays(3) };
                transaction.AutoCollection = new TransactionAutoCollection { ProviderKey = "Stripe", PaymentMethodDescription = "Visa •••• 1881" };
            }

            Assert.True(notice switch
            {
                "reminder" => await service.SendReminderAsync(transaction, TestContext.Current.CancellationToken),
                "invoice" => await service.SendInvoiceAsync(transaction, TestContext.Current.CancellationToken),
                _ => await service.SendUpcomingReminderAsync(transaction, TestContext.Current.CancellationToken),
            });
        }
    }

    private static readonly PartyRef _acme = new(PartyKinds.Account, "acme");

    private static Transaction AccountTransaction()
    {
        var transaction = new Transaction
        {
            ItemId = "tx-1",
            Title = "Order 7",
            OwnerId = "customer-1",
            Currency = "USD",
            TotalAmount = 150m,
            Status = TransactionStatus.Outstanding,
            DueUtc = _now.AddDays(3),
        };

        transaction.SetPayer(_acme);

        return transaction;
    }

    [Fact]
    public async Task SendUpcomingReminderAsync_ForAPaymentTheCustomerMakes_AsksThemToPay()
    {
        // Arrange
        INotificationMessage sent = null;
        var service = CreateService(message => sent = message);
        var transaction = new Transaction
        {
            ItemId = "tx-1",
            Title = "Kitchen remodel — payment 2 of 6",
            OwnerId = "customer-1",
            Currency = "USD",
            TotalAmount = 150m,
            Status = TransactionStatus.Pending,
            DueUtc = _now.AddDays(3),
        };

        // Act
        await service.SendUpcomingReminderAsync(transaction, TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains("sign in to pay", sent.TextBody, StringComparison.Ordinal);
    }

    [Fact]
    public async Task BackgroundTask_SendsTheUpcomingReminderOnlyOnce()
    {
        // Arrange
        var store = new FakeTransactionStore(new Transaction
        {
            ItemId = "tx-1",
            OwnerId = "customer-1",
            Currency = "USD",
            TotalAmount = 150m,
            Status = TransactionStatus.Pending,
            DueUtc = _now.AddDays(2),
            CreatedUtc = _now.AddDays(-30),
        });

        var sent = 0;
        var services = new ServiceCollection()
            .AddSingleton(SiteServiceFactory.Create(new TransactionReminderSettings()))
            .AddSingleton<global::OrchardCore.Modules.IClock>(new TestClock(_now))
            .AddSingleton<ITransactionManager>(TransactionManagerFactory.Create(store))
            .AddSingleton<ITransactionReminderService>(CreateService(_ => sent++))
            .AddLogging()
            .BuildServiceProvider();

        var task = new TransactionReminderBackgroundTask();

        // Act
        await task.DoWorkAsync(services, TestContext.Current.CancellationToken);
        await task.DoWorkAsync(services, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(1, sent);
    }

    [Theory]
    [InlineData("")]
    [InlineData("-3, 0, 7")]
    public async Task BackgroundTask_SendsNothing_WhileAPaymentIsBeingProcessed(string steps)
    {
        // Arrange: one payment coming due and one overdue, each with a payment on its way.
        var events = new RecordingTransactionEventHandler();
        var store = new FakeTransactionStore(
            CreateOwed("coming", _now.AddDays(2)),
            CreateOwed("overdue", _now.AddDays(-10)));

        var inFlight = new Dictionary<string, PaymentAttempt> { ["coming"] = new(), ["overdue"] = new() };
        var paymentsInFlight = new Mock<IPaymentsInFlight>();
        paymentsInFlight.Setup(payments => payments.ListAsync(It.IsAny<CancellationToken>())).ReturnsAsync(() => inFlight);

        var sent = 0;
        var settings = new TransactionReminderSettings
        {
            Steps = [.. steps.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(step => int.Parse(step, System.Globalization.CultureInfo.InvariantCulture))],
        };
        var services = new ServiceCollection()
            .AddSingleton(SiteServiceFactory.Create(settings))
            .AddSingleton<global::OrchardCore.Modules.IClock>(new TestClock(_now))
            .AddSingleton<ITransactionManager>(TransactionManagerFactory.Create(store, events))
            .AddSingleton<ITransactionEventHandler>(events)
            .AddSingleton<ITransactionReminderService>(CreateService(_ => sent++))
            .AddSingleton(paymentsInFlight.Object)
            .AddLogging()
            .BuildServiceProvider();
        var task = new TransactionReminderBackgroundTask();

        // Act
        await task.DoWorkAsync(services, TestContext.Current.CancellationToken);
        var whileProcessing = (sent, events.Overdue.Count);
        inFlight = [];
        await task.DoWorkAsync(services, TestContext.Current.CancellationToken);

        // Assert: neither chased nor overdue until the payment ends, and both as usual after it failed.
        Assert.Equal((0, 0), whileProcessing);
        Assert.Equal(2, sent);
    }

    private static Transaction CreateOwed(string itemId, DateTime dueUtc)
        => new()
        {
            ItemId = itemId,
            OwnerId = "customer-1",
            Currency = "USD",
            TotalAmount = 150m,
            Status = TransactionStatus.Outstanding,
            DueUtc = dueUtc,
            CreatedUtc = _now.AddDays(-30),
        };

    private static DefaultTransactionReminderService CreateService(Action<INotificationMessage> onSend, ISavedPaymentMethodStore cards = null)
        => CreateService((_, message) => onSend(message), cards);

    private static DefaultTransactionReminderService CreateService(List<(string UserId, INotificationMessage Message)> sent, ISavedPaymentMethodStore cards, string[] billingUserIds)
    {
        var source = new Mock<IPartyMemberSource>();
        source.SetupGet(value => value.Kind).Returns(PartyKinds.Account);
        source.Setup(value => value.GetMemberUserIdsAsync(_acme, PartyAccess.Billing, It.IsAny<CancellationToken>())).ReturnsAsync(billingUserIds);

        return CreateService((userId, message) => sent.Add((userId, message)), cards, new PartyMembershipService([source.Object]));
    }

    private static DefaultTransactionReminderService CreateService(Action<string, INotificationMessage> onSend, ISavedPaymentMethodStore cards, IPartyMembershipService membership = null)
    {
        var services = new ServiceCollection();

        if (membership is not null)
        {
            services.AddSingleton(membership);
        }

        if (cards is not null)
        {
            services.AddSingleton(cards);
        }

        var userService = new Mock<IUserService>();
        userService.Setup(service => service.GetUserByUniqueIdAsync(It.IsAny<string>())).ReturnsAsync((string userId) => new User { UserId = userId });

        var notifications = new Mock<INotificationService>();
        notifications
            .Setup(service => service.SendAsync(It.IsAny<object>(), It.IsAny<INotificationMessage>(), It.IsAny<CancellationToken>()))
            .Callback((object user, INotificationMessage message, CancellationToken _) => onSend(((User)user).UserId, message))
            .ReturnsAsync(new NotificationSendResult { SuccessfulCount = 1 });

        return new DefaultTransactionReminderService(
            TestCustomerOwnerNotifier.Create(notifications.Object, userService.Object, Mock.Of<ICustomerContactResolver>(), new ServiceCollection().BuildServiceProvider()),
            services.BuildServiceProvider(),
            new TestClock(_now),
            null,
            NullLogger<DefaultTransactionReminderService>.Instance,
            new PassThroughStringLocalizer<DefaultTransactionReminderService>());
    }
}
