using System.Security.Claims;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Core.Handlers;
using CrestApps.OrchardCore.Checkout.Core.Models;
using CrestApps.OrchardCore.Checkout.Core.Services;
using CrestApps.OrchardCore.Checkout.Handlers;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Checkout.Tasks;
using CrestApps.OrchardCore.Customers.Models;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Tests.Checkout;
using CrestApps.OrchardCore.Tests.Checkout.Fakes;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Transactions.Core;
using CrestApps.OrchardCore.Transactions.Core.Models;
using CrestApps.OrchardCore.Transactions.Core.Services;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Entities;
using OrchardCore.Settings;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Transactions.LatePayments;

/// <summary>
/// A transaction, the real checkout engine, charge command, charge schedule and return handling around it, and a
/// <see cref="SlowPaymentProvider"/>. Only the stores are in memory.
/// </summary>
internal sealed class LatePaymentHarness
{
    public const string TransactionId = "transaction-1";
    public const string CardId = "card-1";

    public static readonly DateTime Start = new(2026, 10, 1, 12, 0, 0, DateTimeKind.Utc);

    private readonly ServiceProvider _services;

    public LatePaymentHarness(decimal owed = 100m, int[] chargeRetryDays = null, string staffName = null, ITransactionEventHandler firstEventHandler = null)
    {
        Clock = new TestClock(Start);
        Attempts = new InMemoryPaymentAttemptStore { Clock = Clock };
        Transactions = new FakeTransactionStore(new Transaction
        {
            ItemId = TransactionId,
            OwnerId = "customer-1",
            OwnerKind = CustomerOwnerKind.Authenticated,
            Title = "October hosting",
            Currency = "USD",
            Amount = owed,
            TotalAmount = owed,
            Status = TransactionStatus.Outstanding,
            DueUtc = Start,
            CreatedUtc = Start.AddDays(-10),
            UpdatedUtc = Start.AddDays(-10),
            AutoCharge = new TransactionAutoCharge { SavedPaymentMethodId = CardId, NextAttemptUtc = Start },
        });

        DefaultCard = KeepCard(CardId, "pm_1", "4242");

        var cards = new Mock<ISavedPaymentMethodStore>();
        cards
            .Setup(store => store.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string id, CancellationToken _) => Cards.GetValueOrDefault(id));
        cards
            .Setup(store => store.GetDefaultAsync(It.IsAny<PartyRef>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => DefaultCard);

        var site = new SiteSettings();

        if (chargeRetryDays is not null)
        {
            site.Put(new TransactionReminderSettings { ChargeRetryDays = chargeRetryDays });
        }

        var issues = new Mock<IPaymentIssueRecorder>();
        issues
            .Setup(recorder => recorder.RecordAsync(It.IsAny<PaymentIssue>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((PaymentIssue issue, CancellationToken _) =>
            {
                Issues.Add(issue);

                return true;
            });

        // Set here, in the test's own flow: set where the services are first used, it would be gone when that call returns.
        var accessor = new HttpContextAccessor { HttpContext = staffName is null ? null : SignedIn(staffName) };
        var services = new ServiceCollection();
        var session = new Mock<ISession> { DefaultValue = DefaultValue.Mock }.Object;
        var distributedLock = Lock;
        var resolver = new CheckoutPaymentProviderResolver([Provider]);

        services.AddLogging();
        services.AddSingleton(Mock.Of<ISiteService>(service => service.GetSiteSettingsAsync() == Task.FromResult<ISite>(site)));
        services.AddSingleton<IPaymentAttemptStore>(Attempts);
        services.AddSingleton<ICheckoutPaymentProviderResolver>(resolver);
        services.AddSingleton<ICheckoutPaymentProvider>(Provider);
        services.AddSingleton(cards.Object);
        services.AddSingleton(issues.Object);
        services.AddSingleton<ITransactionStore>(Transactions);

        if (firstEventHandler is not null)
        {
            services.AddSingleton(firstEventHandler);
        }

        services.AddSingleton<ITransactionEventHandler>(Events);
        services.AddSingleton<IPaymentRefundStore>(Refunds);
        services.AddSingleton<ITransactionManager>(sp => new TransactionManager(Transactions, [], sp, NullLogger<CrestApps.Core.Services.CatalogManager<Transaction>>.Instance));
        services.AddSingleton<ITransactionSettlementService>(sp => new TransactionSettlementService(
            sp.GetRequiredService<ITransactionManager>(),
            sp,
            Clock,
            NullLogger<TransactionSettlementService>.Instance,
            new PassThroughStringLocalizer<TransactionSettlementService>()));
        services.AddSingleton<ICheckoutHandler>(sp => new TransactionSettlementCheckoutHandler(
            sp.GetRequiredService<ITransactionManager>(),
            Attempts,
            sp.GetRequiredService<ITransactionSettlementService>(),
            resolver,
            sp,
            NullLogger<TransactionSettlementCheckoutHandler>.Instance,
            new PassThroughStringLocalizer<TransactionSettlementCheckoutHandler>()));
        services.AddSingleton<ICheckoutHandler>(new PaymentCheckoutHandler(
            new CheckoutInvoiceBuilder(
                Mock.Of<ISiteService>(service => service.GetSiteSettingsAsync() == Task.FromResult<ISite>(site)),
                new DefaultCheckoutDiscountService([], NullLogger<DefaultCheckoutDiscountService>.Instance),
                new NullCheckoutTaxService()),
            CheckoutTestHelpers.CreatePaymentSessionCache(),
            new PassThroughStringLocalizer<PaymentCheckoutHandler>()));
        services.AddSingleton<ICheckoutSessionStore>(sp => new InMemoryCheckoutSessionStore(sp.GetServices<ICheckoutHandler>()));
        services.AddSingleton<ICheckoutRefundService>(sp => new DefaultCheckoutRefundService(
            sp.GetRequiredService<ICheckoutSessionStore>(),
            Attempts,
            Refunds,
            new CheckoutPaymentRefundProviderResolver([], NullLogger<CheckoutPaymentRefundProviderResolver>.Instance),
            distributedLock,
            [],
            Clock,
            session,
            sp,
            NullLogger<DefaultCheckoutRefundService>.Instance));
        services.AddSingleton<ICheckoutEngine>(sp => new DefaultCheckoutEngine(
            sp.GetRequiredService<ICheckoutSessionStore>(),
            Attempts,
            resolver,
            new CheckoutRecurringPaymentProviderResolver([], NullLogger<CheckoutRecurringPaymentProviderResolver>.Instance),
            new CheckoutReconciliationService(Attempts, resolver, Clock, NullLogger<CheckoutReconciliationService>.Instance),
            sp.GetRequiredService<ICheckoutRefundService>(),
            sp.GetServices<ICheckoutHandler>(),
            distributedLock,
            session,
            Clock,
            NullLogger<DefaultCheckoutEngine>.Instance,
            sp.GetServices<ICheckoutPaymentGate>(),
            new CheckoutPaymentRecorders(issues.Object)));
        services.AddSingleton<ITransactionCommandService>(sp => TransactionCommandServiceFactory.Create(
            sp.GetRequiredService<ITransactionManager>(),
            Clock,
            sp,
            distributedLock,
            httpContextAccessor: accessor,
            logger: Log));
        services.AddSingleton<ISavedPaymentMethodChargeService>(sp => new DefaultSavedPaymentMethodChargeService(
            sp.GetRequiredService<ITransactionManager>(),
            sp.GetRequiredService<ITransactionCommandService>(),
            distributedLock,
            session,
            Mock.Of<ISiteService>(service => service.GetSiteSettingsAsync() == Task.FromResult<ISite>(site)),
            Clock,
            sp,
            NullLogger<DefaultSavedPaymentMethodChargeService>.Instance,
            new PassThroughStringLocalizer<DefaultSavedPaymentMethodChargeService>()));

        // What the Transactions and Checkout features register to resolve payments late.
        services.AddSingleton<TransactionsBeingCharged>();
        services.AddSingleton<IPaymentsInFlight>(sp => new PaymentsInFlight(sp));
        services.AddSingleton<ICheckoutPaymentGate>(sp => new PaymentInFlightGate(
            sp.GetRequiredService<IPaymentsInFlight>(),
            sp.GetRequiredService<ITransactionManager>(),
            sp.GetRequiredService<TransactionsBeingCharged>(),
            distributedLock,
            new PassThroughStringLocalizer<PaymentInFlightGate>()));
        services.AddSingleton<ICheckoutPaymentGate>(Gate);
        services.AddSingleton<ITransactionChargeHold>(Hold);
        services.AddSingleton<IPaymentEvent>(sp => new TransactionPaymentReturnedHandler(sp));
        services.AddSingleton<IPaymentEvent>(PaymentEvents);
        services.Configure<PaymentFailureRetryOptions>(options =>
        {
            options.RetryDays[PaymentFailureKinds.MethodInvalid] = [];
            options.RetryDays[PaymentFailureKinds.AuthorizationRevoked] = [];
            options.RetryDays[PaymentFailureKinds.NotRepeatable] = [];
        });
        services.AddSingleton<IPaymentResolutionService>(sp => new DefaultPaymentResolutionService(
            Attempts,
            sp.GetRequiredService<ICheckoutEngine>(),
            resolver,
            sp.GetRequiredService<ICheckoutSessionStore>(),
            Refunds,
            distributedLock,
            session,
            Clock,
            Options.Create(ResolutionOptions),
            sp,
            NullLogger<DefaultPaymentResolutionService>.Instance,
            new PassThroughStringLocalizer<DefaultPaymentResolutionService>()));

        _services = services.BuildServiceProvider();
    }

    public TestClock Clock { get; }

    public PaymentResolutionOptions ResolutionOptions { get; } = new();

    public SlowPaymentProvider Provider { get; } = new();

    /// <summary>
    /// Gets the lock every service of the harness takes.
    /// </summary>
    public HookedDistributedLock Lock { get; } = new();

    /// <summary>
    /// Gets what the transaction commands logged.
    /// </summary>
    public CommandLog Log { get; } = new();

    /// <summary>
    /// Gets a check of another module that can refuse a payment before the provider is asked.
    /// </summary>
    public RefusingGate Gate { get; } = new();

    /// <summary>
    /// Gets what another module has charges wait for.
    /// </summary>
    public ChargeHold Hold { get; } = new();

    public InMemoryPaymentAttemptStore Attempts { get; }

    public FakeTransactionStore Transactions { get; }

    public InMemoryPaymentRefundStore Refunds { get; } = new();

    public RecordingTransactionEventHandler Events { get; } = new();

    public ReturnRecorder PaymentEvents { get; } = new();

    public List<PaymentIssue> Issues { get; } = [];

    /// <summary>
    /// Gets the payment methods the customer keeps, by identifier.
    /// </summary>
    public Dictionary<string, CustomerPaymentMethod> Cards { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets or sets the payment method charged when a charge names none.
    /// </summary>
    public CustomerPaymentMethod DefaultCard { get; set; }

    public Transaction Transaction => Transactions.Transactions.Single();

    private static DefaultHttpContext SignedIn(string name)
        => new()
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "staff-1"), new Claim(ClaimTypes.Name, name)], "test")),
        };

    public PaymentAttempt Attempt => Assert.Single(AllAttempts);

    public IReadOnlyCollection<PaymentAttempt> AllAttempts => Attempts.GetAllAsync().AsTask().GetAwaiter().GetResult();

    public ICheckoutEngine Engine => Get<ICheckoutEngine>();

    public ITransactionCommandService Commands => Get<ITransactionCommandService>();

    public IPaymentResolutionService Resolution => Get<IPaymentResolutionService>();

    public T Get<T>()
        => _services.GetRequiredService<T>();

    public CustomerPaymentMethod KeepCard(string id, string reference, string last4)
        => Cards[id] = new CustomerPaymentMethod
        {
            ItemId = id,
            OwnerId = "customer-1",
            Owner = new PartyRef(PartyKinds.User, "customer-1"),
            PaymentMethod = new SavedPaymentMethod
            {
                ProviderKey = SlowPaymentProvider.ProviderKey,
                CustomerReference = "cus_1",
                PaymentMethodReference = reference,
                Brand = "visa",
                Last4 = last4,
                ExpirationMonth = 12,
                ExpirationYear = 2030,
            },
        };

    /// <summary>
    /// What the hourly task does for the transaction, when its next charge is due.
    /// </summary>
    public async Task<SavedPaymentMethodChargeResult> RunDueChargeAsync()
        => Transaction.AutoCharge is { } charge && charge.NextAttemptUtc <= Clock.UtcNow
            ? await Get<ISavedPaymentMethodChargeService>().ChargeAsync(TransactionId, TestContext.Current.CancellationToken)
            : null;

    /// <summary>
    /// Lets time pass, with the hourly charge task running all along.
    /// </summary>
    public async Task PassAsync(TimeSpan time)
    {
        var until = Clock.UtcNow + time;

        while (Clock.UtcNow < until)
        {
            Clock.UtcNow += TimeSpan.FromHours(1);
            await RunDueChargeAsync();
        }
    }

    /// <summary>
    /// The customer opens the transaction's pay link and goes to pay.
    /// </summary>
    public async Task<PaymentBeginOutcome> PayByLinkAsync()
        => await BeginAsync(await OpenPayLinkAsync());

    public async Task<string> OpenPayLinkAsync()
        => (await Engine.StartAsync(
            new StartCheckoutRequest { ReferenceType = "Transaction", ReferenceId = TransactionId, OwnerId = "customer-1" },
            TestContext.Current.CancellationToken)).SessionId;

    public Task<PaymentBeginOutcome> BeginAsync(string sessionId)
        => Engine.BeginPaymentAsync(sessionId, new BeginPaymentOptions { ProviderKey = SlowPaymentProvider.ProviderKey }, TestContext.Current.CancellationToken);

    /// <summary>
    /// What the task that runs every five minutes does for payments and checkouts nobody finished.
    /// </summary>
    public Task SweepAsync()
        => new CheckoutReconciliationBackgroundTask(Clock).DoWorkAsync(_services, TestContext.Current.CancellationToken);

    /// <summary>
    /// Counts the entries of a type on the transaction's timeline.
    /// </summary>
    public int Count(TransactionEventType type)
        => Transaction.Events.Count(entry => entry.Type == type);

    /// <summary>
    /// The provider's notice about the only charge there is.
    /// </summary>
    public PaymentResolutionContext Notice(string kind = null, string code = null, string reason = null)
        => new()
        {
            PaymentAttemptId = Attempt.ItemId,
            ProviderKey = SlowPaymentProvider.ProviderKey,
            FailureKind = kind,
            ReasonCode = code,
            Reason = reason,
        };
}

/// <summary>
/// Hears of returned payments, and can fail the first times it does.
/// </summary>
internal sealed class ReturnRecorder : PaymentEventBase
{
    public List<PaymentReturnedContext> Returned { get; } = [];

    public Queue<Exception> Failures { get; } = new();

    public override Task PaymentReturnedAsync(PaymentReturnedContext context, CancellationToken cancellationToken = default)
    {
        if (Failures.TryDequeue(out var failure))
        {
            throw failure;
        }

        Returned.Add(context);

        return Task.CompletedTask;
    }
}

/// <summary>
/// Has charges wait while it has a reason.
/// </summary>
internal sealed class ChargeHold : ITransactionChargeHold
{
    public string Reason { get; set; }

    public Task<string> GetReasonAsync(Transaction transaction, CancellationToken cancellationToken = default)
        => Task.FromResult(Reason);
}

/// <summary>
/// Refuses payments while it is told to.
/// </summary>
internal sealed class RefusingGate : ICheckoutPaymentGate
{
    public string Reason { get; set; }

    public Task BeginningAsync(CheckoutPaymentBeginningContext context, CancellationToken cancellationToken = default)
    {
        if (Reason is not null)
        {
            context.Refuse(Reason);
        }

        return Task.CompletedTask;
    }
}

/// <summary>
/// Keeps the warnings the transaction commands log.
/// </summary>
internal sealed class CommandLog : ILogger<DefaultTransactionCommandService>
{
    public List<string> Warnings { get; } = [];

    public IDisposable BeginScope<TState>(TState state)
        where TState : notnull
        => null;

    public bool IsEnabled(LogLevel logLevel)
        => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception exception, Func<TState, Exception, string> formatter)
    {
        if (logLevel == LogLevel.Warning)
        {
            Warnings.Add(formatter(state, exception));
        }
    }
}
