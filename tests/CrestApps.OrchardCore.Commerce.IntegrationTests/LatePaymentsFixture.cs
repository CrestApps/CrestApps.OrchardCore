using System.Collections.Concurrent;
using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Handlers;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Checkout.Tasks;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Transactions;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using CrestApps.OrchardCore.Users;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.BackgroundTasks;
using OrchardCore.ContentManagement;
using OrchardCore.Environment.Shell;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Commerce.IntegrationTests;

/// <summary>
/// A site with accounts and invoices whose saved payment methods are bank accounts at <see cref="SlowBank"/>, which
/// settles in days. Background tasks run when a test says so.
/// </summary>
public sealed class LatePaymentsFixture : IAsyncLifetime
{
    private static readonly string[] _features =
    [
        UsersConstants.Feature.Account,
        AccountsConstants.MembersFeature,
        CheckoutConstants.Features.TestProvider,
        InvoicingConstants.Features.Area,
        InvoicingConstants.Features.Collections,
        TransactionsConstants.Features.Notification,
    ];

    private OrchardTestHost _host;

    /// <summary>
    /// Gets the bank.
    /// </summary>
    public SlowBank Bank { get; } = new();

    /// <summary>
    /// Gets what the ledger told its handlers.
    /// </summary>
    public LedgerRecorder Ledger { get; } = new();

    /// <summary>
    /// Gets what keeps checkouts from completing.
    /// </summary>
    public UnfulfillableCheckouts Unfulfillable { get; } = new();

    public async ValueTask InitializeAsync()
    {
        _host = await OrchardTestHost.StartAsync(new OrchardTestHostOptions
        {
            ApplicationAssembly = typeof(LatePaymentsFixture).Assembly,
            Name = "late-payments",
            RunBackgroundTasks = false,
            ConfigureOrchard = builder => builder.ConfigureServices(services => services
                .AddSingleton<ICheckoutPaymentProvider>(Bank)
                .AddSingleton<ICheckoutHandler>(Unfulfillable)
                .AddSingleton<ITransactionEventHandler>(Ledger)
                .AddSingleton<ITransactionPaymentHandler>(Ledger)),
        });

        await _host.SetupTenantAsync(ShellSettings.DefaultShellName, OrchardTestHost.BlankRecipe, _features);
    }

    public Task<T> InTenantAsync<T>(Func<IServiceProvider, Task<T>> operation)
        => _host.InTenantAsync(ShellSettings.DefaultShellName, operation);

    public Task InTenantAsync(Func<IServiceProvider, Task> operation)
        => _host.InTenantAsync(ShellSettings.DefaultShellName, operation);

    /// <summary>
    /// Runs a background task of the site once, by the name of its class.
    /// </summary>
    public Task RunTaskAsync(string name)
        => InTenantAsync(services => services.GetServices<IBackgroundTask>().Single(task => task.GetType().Name == name)
            .DoWorkAsync(services, TestContext.Current.CancellationToken));

    /// <summary>
    /// Runs the task that reconciles checkouts once, as it runs when the payments of a moment ago are old enough for it.
    /// </summary>
    public Task ReconcileCheckoutsAsync()
        => InTenantAsync(services => new CheckoutReconciliationBackgroundTask(new LaterClock(services.GetRequiredService<IClock>(), TimeSpan.FromMinutes(5)))
            .DoWorkAsync(services, TestContext.Current.CancellationToken));

    /// <summary>
    /// Issues an invoice of 100 USD, 20 days overdue, to a new account that keeps a bank account, and schedules its charge.
    /// </summary>
    public async Task<OverdueInvoice> IssueOverdueInvoiceAsync()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var name = "Fabrikam " + Guid.NewGuid().ToString("N")[..8];

        var account = await InTenantAsync(async services =>
        {
            var contentManager = services.GetRequiredService<IContentManager>();
            var contentItem = await contentManager.NewAsync("Account");
            contentItem.DisplayText = name;
            await contentManager.CreateAsync(contentItem, VersionOptions.Published);

            var party = new PartyRef(PartyKinds.Account, contentItem.ContentItemId);

            await services.GetRequiredService<ISavedPaymentMethodStore>().SaveAsync(
                party,
                new SavedPaymentMethod { ProviderKey = SlowBank.ProviderKey, CustomerReference = "customer-1", PaymentMethodReference = "account-1", Brand = "Contoso Bank", Last4 = "6789" },
                cancellationToken: cancellationToken);

            return party;
        });

        var draftId = await InTenantAsync(async services =>
        {
            var manager = services.GetRequiredService<IInvoiceManager>();
            var invoice = await manager.NewAsync(cancellationToken: cancellationToken);
            var today = DateOnly.FromDateTime(DateTime.UtcNow);

            invoice.Currency = "USD";
            invoice.IssueDate = today.AddDays(-50);
            invoice.DueDate = today.AddDays(-20);
            invoice.BillTo = new DocumentParty
            {
                Party = account,
                Contact = new() { Name = name, Email = "ap@example.com" },
            };
            invoice.Lines.Add(new DocumentLine { Id = "line-1", Name = "Consulting", Quantity = 2m, UnitPrice = 50m });

            await manager.CreateAsync(invoice, cancellationToken);

            return invoice.ItemId;
        });

        var transactionId = await InTenantAsync(async services =>
        {
            var issued = await services.GetRequiredService<IInvoiceCommandService>().IssueAsync(draftId, cancellationToken);
            Assert.True(issued.Succeeded, string.Join(" ", issued.Errors));

            return issued.Invoice.TransactionId;
        });

        await InTenantAsync(async services =>
        {
            var scheduled = await services.GetRequiredService<ISavedPaymentMethodChargeService>().ScheduleAsync(transactionId, null, DateTime.UtcNow.AddMinutes(-1), cancellationToken);
            Assert.True(scheduled.Succeeded, string.Join(" ", scheduled.Errors));
        });

        return new OverdueInvoice(draftId, transactionId);
    }

    public async ValueTask DisposeAsync()
    {
        if (_host is not null)
        {
            await _host.DisposeAsync();
        }
    }
}

/// <summary>
/// Fails the completion of the checkouts that pay the transactions a test names, as a plan whose user name was taken does.
/// </summary>
public sealed class UnfulfillableCheckouts : CheckoutHandlerBase
{
    /// <summary>
    /// Gets the transactions, by identifier.
    /// </summary>
    public ConcurrentDictionary<string, bool> TransactionIds { get; } = [];

    public override Task CompletingAsync(CheckoutFlowCompletingContext context)
        => context.Flow.Session is CheckoutSession { ReferenceId: { } id } && TransactionIds.ContainsKey(id)
            ? throw new InvalidOperationException("The user name was taken.")
            : Task.CompletedTask;
}

/// <summary>
/// The clock of the site, ahead by some time.
/// </summary>
internal sealed class LaterClock : IClock
{
    private readonly IClock _clock;
    private readonly TimeSpan _ahead;

    public LaterClock(IClock clock, TimeSpan ahead)
    {
        _clock = clock;
        _ahead = ahead;
    }

    public DateTime UtcNow => _clock.UtcNow + _ahead;

    public ITimeZone GetTimeZone(string timeZoneId) => _clock.GetTimeZone(timeZoneId);

    public ITimeZone[] GetTimeZones() => _clock.GetTimeZones();

    public ITimeZone GetSystemTimeZone() => _clock.GetSystemTimeZone();

    public DateTimeOffset ConvertToTimeZone(DateTimeOffset dateTimeOffset, ITimeZone timeZone) => _clock.ConvertToTimeZone(dateTimeOffset, timeZone);
}

/// <summary>
/// An invoice of one test, and the transaction it is owed on.
/// </summary>
public sealed record OverdueInvoice(string InvoiceId, string TransactionId);

/// <summary>
/// A payment provider that debits bank accounts: a debit is accepted at once, and what became of it is known when a test
/// says so.
/// </summary>
public sealed class SlowBank : ICheckoutPaymentProvider
{
    public const string ProviderKey = "slow-bank";

    private readonly ConcurrentDictionary<string, PaymentVerificationResult> _debits = [];

    public string Key => ProviderKey;

    public string DisplayName => "Slow bank";

    public PaymentProviderCapabilities Capabilities { get; } = new()
    {
        SupportsOneTimePayments = true,
        SupportsSavedPaymentMethods = true,
        SupportsEmbeddedElements = true,
    };

    /// <summary>
    /// Gets the debits asked for, by transaction.
    /// </summary>
    public ConcurrentQueue<(string TransactionId, string AttemptId)> Debits { get; } = [];

    /// <summary>
    /// Says what became of a debit.
    /// </summary>
    public void Settle(string attemptId, PaymentStatus status, string failureKind = null, string failureReason = null)
        => _debits.AddOrUpdate(
            attemptId,
            _ => throw new InvalidOperationException($"There is no debit for the payment attempt '{attemptId}'."),
            (_, debit) => New(debit.TransactionId, debit.Amount, debit.TaxAmount, debit.Currency, status, failureKind, failureReason));

    public Task<PaymentBeginResult> BeginAsync(BeginPaymentContext context, CancellationToken cancellationToken = default)
    {
        var attempt = context.Attempt;
        var reference = "debit_" + attempt.ItemId;

        Debits.Enqueue((attempt.ReferenceId, attempt.ItemId));
        _debits.TryAdd(attempt.ItemId, New(reference, attempt.ExpectedAmount, attempt.ExpectedTaxAmount, attempt.Currency, PaymentStatus.Processing));

        return Task.FromResult(PaymentBeginResult.Success(reference));
    }

    public Task<PaymentVerificationResult> VerifyAsync(VerifyPaymentContext context, CancellationToken cancellationToken = default)
        => Task.FromResult(_debits.TryGetValue(context.Attempt.ItemId, out var debit) ? debit : new PaymentVerificationResult { Status = PaymentStatus.Unknown });

    public Task<PaymentCancelResult> CancelAsync(CancelPaymentContext context, CancellationToken cancellationToken = default)
        => Task.FromResult(PaymentCancelResult.Pending());

    private static PaymentVerificationResult New(string reference, decimal amount, decimal taxAmount, string currency, PaymentStatus status, string failureKind = null, string failureReason = null)
        => new()
        {
            Status = status,
            ReportsAuthoritativeAmount = true,
            TransactionId = reference,
            Amount = amount,
            TaxAmount = taxAmount,
            Currency = currency,
            GatewayMode = GatewayMode.Testing,
            FailureKind = failureKind,
            FailureReason = failureReason,
        };
}

/// <summary>
/// Keeps which transactions the ledger said were paid, overdue or returned. What it is told of a payment is what sends
/// the payment's receipt.
/// </summary>
public sealed class LedgerRecorder : TransactionEventHandlerBase, ITransactionPaymentHandler
{
    public ConcurrentQueue<string> Paid { get; } = [];

    public ConcurrentQueue<string> Overdue { get; } = [];

    public ConcurrentQueue<string> Returned { get; } = [];

    public Task PaymentRecordedAsync(TransactionPaymentRecordedContext context, CancellationToken cancellationToken = default)
    {
        Paid.Enqueue(context.Transaction.ItemId);

        return Task.CompletedTask;
    }

    public override Task BecameOverdueAsync(Transaction transaction, CancellationToken cancellationToken = default)
    {
        Overdue.Enqueue(transaction.ItemId);

        return Task.CompletedTask;
    }

    public override Task PaymentReturnedAsync(Transaction transaction, TransactionEvent reversal, TransactionEvent payment, CancellationToken cancellationToken = default)
    {
        Returned.Enqueue(transaction.ItemId);

        return Task.CompletedTask;
    }
}
