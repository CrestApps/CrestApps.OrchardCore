using System.Collections.Concurrent;
using System.Reflection;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.Tests.Subscriptions.Fakes;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Locking;
using OrchardCore.Locking.Distributed;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Invoicing;

/// <summary>
/// A payment schedule set on an invoice (amounts or percents with due dates) is split on the ledger by the installment
/// plan service when the invoice is issued; the invoice then owes and is paid by what its payments owe and are paid, and
/// is voided by canceling them. A schedule that does not add up, or starts before the issue date, refuses the issue.
/// </summary>
public sealed class InvoicePaymentScheduleTests
{
    private static readonly DateOnly _today = DateOnly.FromDateTime(InvoicingTestHarness.Now);

    [Fact]
    public async Task APercentSchedule_IsSplitOnTheLedgerAtIssue_AndTheInvoiceFollowsItsPayments()
    {
        // Arrange: a $1,000 invoice, 30% in two weeks and 70% in six.
        await using var harness = await InvoicingTestHarness.CreateAsync(configureServices: services => services.AddScoped<IInstallmentPlanService, FakeSchedulePlanService>());
        var draft = await harness.CreateDraftAsync(invoice =>
        {
            invoice.Lines[0].UnitPrice = 500m;
            invoice.Schedule = [new() { DueDate = _today.AddDays(14), Percent = 30m }, new() { DueDate = _today.AddDays(42), Percent = 70m }];
        });

        // Act
        var issued = await harness.RunAsync(commands => commands.IssueAsync(draft.ItemId, TestContext.Current.CancellationToken));
        var afterIssue = await harness.FindInvoiceAsync(draft.ItemId);
        var onReplacedDebt = await harness.OnLedgerAsync(ledger => ledger.RecordOfflinePaymentAsync(afterIssue.TransactionId, 100m, "check", null, TestContext.Current.CancellationToken));
        var first = afterIssue.Schedule[0].TransactionId;
        await harness.OnLedgerAsync(ledger => ledger.RecordOfflinePaymentAsync(first, 300m, "check", null, TestContext.Current.CancellationToken));
        var afterFirst = await harness.FindInvoiceAsync(draft.ItemId);
        await harness.OnLedgerAsync(ledger => ledger.RecordOfflinePaymentAsync(afterIssue.Schedule[1].TransactionId, 700m, "check", null, TestContext.Current.CancellationToken));
        var afterSecond = await harness.FindInvoiceAsync(draft.ItemId);

        // Assert
        Assert.True(issued.Succeeded, string.Join(" ", issued.Errors));
        Assert.False(string.IsNullOrEmpty(afterIssue.InstallmentPlanId));
        Assert.Equal([300m, 700m], afterIssue.Schedule.Select(part => part.IssuedAmount));
        Assert.Equal((InvoiceStatus.Open, 1000m, InvoiceSettlement.Unpaid), (afterIssue.Status, afterIssue.AmountDue, afterIssue.Settlement));
        Assert.Equal(TransactionStatus.Canceled, (await harness.FindTransactionAsync(afterIssue.TransactionId)).Status);
        Assert.False(onReplacedDebt.Succeeded);
        Assert.Equal((300m, 700m, InvoiceSettlement.PartiallyPaid), (afterFirst.AmountPaid, afterFirst.AmountDue, afterFirst.Settlement));
        Assert.Equal((1000m, 0m, InvoiceSettlement.Paid), (afterSecond.AmountPaid, afterSecond.AmountDue, afterSecond.Settlement));
    }

    [Fact]
    public async Task AStatement_CountsAnInvoicePaidInParts_ByTheDayOfEachPartStillOwed()
    {
        // Arrange: three parts of $40, and the first one is paid.
        await using var harness = await InvoicingTestHarness.CreateAsync(configureServices: services => services.AddScoped<IInstallmentPlanService, FakeSchedulePlanService>());
        var customer = new PartyRef(PartyKinds.User, "u-parts");
        var draft = await harness.CreateDraftAsync(invoice =>
        {
            invoice.BillTo = new DocumentParty { Party = customer, Contact = new ContactInfo { Name = "Fabrikam Ltd.", Email = "ap@fabrikam.example" } };
            invoice.Lines[0].Quantity = 1m;
            invoice.Lines[0].UnitPrice = 120m;
            invoice.Schedule = [new() { DueDate = _today.AddDays(5), Amount = 40m }, new() { DueDate = _today.AddDays(30), Amount = 40m }, new() { DueDate = _today.AddDays(60), Amount = 40m }];
        });
        var issued = await harness.RunAsync(commands => commands.IssueAsync(draft.ItemId, TestContext.Current.CancellationToken));
        Assert.True(issued.Succeeded, string.Join(" ", issued.Errors));
        var invoice = await harness.FindInvoiceAsync(draft.ItemId);
        await harness.OnLedgerAsync(ledger => ledger.RecordOfflinePaymentAsync(invoice.Schedule[0].TransactionId, 40m, "check", null, TestContext.Current.CancellationToken));

        // Act: 13 days after the second part was due.
        var statement = await harness.InScopeAsync(services => services.GetRequiredService<IInvoiceStatementService>().BuildAsync(new InvoiceStatementRequest
        {
            Party = customer,
            Kind = InvoiceStatementKind.OpenItem,
            To = _today.AddDays(43),
            Currency = invoice.Currency,
        }, TestContext.Current.CancellationToken));

        var activity = await harness.InScopeAsync(services => services.GetRequiredService<IInvoiceStatementService>().BuildAsync(new InvoiceStatementRequest
        {
            Party = customer,
            Kind = InvoiceStatementKind.Activity,
            From = _today.AddDays(-5),
            To = _today.AddDays(43),
            Currency = invoice.Currency,
        }, TestContext.Current.CancellationToken));

        // Assert: what was charged and paid has the payment of the part, and not the debt that the parts replaced.
        Assert.Equal([(120m, 0m, 120m), (0m, 40m, 80m)], activity.Lines.Select(line => (line.Charge, line.Credit, line.Balance)));
        Assert.Equal(80m, activity.ClosingBalance);

        var item = Assert.Single(statement.OpenItems);
        Assert.Equal((_today.AddDays(30), 13), (item.DueDate, item.DaysOverdue));
        Assert.Equal([40m, 40m, 0m, 0m, 0m], statement.Aging);
        Assert.Equal(80m, statement.ClosingBalance);
    }

    [Fact]
    public async Task ALaterPartPaidOnItsOwn_LeavesTheEarlierOneLate()
    {
        // Arrange: three parts of $40. The charge of the first one failed, and the last one is paid.
        await using var harness = await InvoicingTestHarness.CreateAsync(configureServices: services => services.AddScoped<IInstallmentPlanService, FakeSchedulePlanService>());
        var draft = await harness.CreateDraftAsync(invoice =>
        {
            invoice.BillTo = new DocumentParty { Party = new PartyRef(PartyKinds.User, "u-parts"), Contact = new ContactInfo { Name = "Fabrikam Ltd.", Email = "ap@fabrikam.example" } };
            invoice.Lines[0].Quantity = 1m;
            invoice.Lines[0].UnitPrice = 120m;
            invoice.Schedule = [new() { DueDate = _today, Amount = 40m }, new() { DueDate = _today.AddDays(30), Amount = 40m }, new() { DueDate = _today.AddDays(60), Amount = 40m }];
        });
        var issued = await harness.RunAsync(commands => commands.IssueAsync(draft.ItemId, TestContext.Current.CancellationToken));
        Assert.True(issued.Succeeded, string.Join(" ", issued.Errors));
        var invoice = await harness.FindInvoiceAsync(draft.ItemId);

        // Act
        await harness.OnLedgerAsync(ledger => ledger.RecordOfflinePaymentAsync(invoice.Schedule[2].TransactionId, 40m, "check", null, TestContext.Current.CancellationToken));
        invoice = await harness.FindInvoiceAsync(draft.ItemId);
        var overdueToday = await FindOverdueAsync(_today);
        var overdueTomorrow = await FindOverdueAsync(_today.AddDays(1));
        var reminded = await harness.InScopeAsync(services => services.GetRequiredService<IInvoiceSender>().SendAsync(new InvoiceSendRequest { InvoiceId = draft.ItemId, IsReminder = true }, TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal([40m, 40m, 0m], invoice.Schedule.Select(part => part.OutstandingAmount.Value));
        Assert.Equal([(_today, 40m), (_today.AddDays(30), 40m)], InvoiceAging.OwedByDay(invoice, _today));
        Assert.Equal(_today, InvoiceAging.DueDate(invoice));
        Assert.False(InvoiceLifecycle.IsOverdue(invoice, _today));
        Assert.True(InvoiceLifecycle.IsOverdue(invoice, _today.AddDays(1)));
        Assert.Equal(0, overdueToday);
        Assert.Equal(1, overdueTomorrow);

        // The reminder asks for the part that is due, not for the one that isn't yet.
        Assert.True(reminded.Succeeded, string.Join(" ", reminded.Errors));
        var text = harness.Emails[^1].Content.Text;
        Assert.Contains($"{invoice.Currency} 40.00 of invoice {invoice.Number} is still to be paid", text, StringComparison.Ordinal);
        Assert.Contains($"Due date: {_today:d}.", text, StringComparison.Ordinal);
        Assert.Contains($"{invoice.Currency} 40.00 of the invoice is due later.", text, StringComparison.Ordinal);

        async Task<int> FindOverdueAsync(DateOnly day)
            => (await harness.InScopeAsync(services => services.GetRequiredService<IInvoiceStore>().PageAsync(1, 10, new InvoiceQuery { OverdueOn = day }, TestContext.Current.CancellationToken))).Count;
    }

    [Fact]
    public async Task ASchedule_ThatDoesNotAddUp_OrStartsBeforeTheIssueDate_RefusesTheIssue()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync(configureServices: services => services.AddScoped<IInstallmentPlanService, FakeSchedulePlanService>());
        var shortAmounts = await harness.CreateDraftAsync(invoice => invoice.Schedule = [new() { DueDate = _today.AddDays(10), Amount = 40m }, new() { DueDate = _today.AddDays(20), Amount = 40m }]);
        var early = await harness.CreateDraftAsync(invoice => invoice.Schedule = [new() { DueDate = _today.AddDays(-1), Percent = 50m }, new() { DueDate = _today.AddDays(20), Percent = 50m }]);
        var mixed = await harness.CreateDraftAsync(invoice => invoice.Schedule = [new() { DueDate = _today.AddDays(5), Percent = 50m }, new() { DueDate = _today.AddDays(20), Amount = 50m }]);

        // Act
        var results = new[]
        {
            await harness.RunAsync(commands => commands.IssueAsync(shortAmounts.ItemId, TestContext.Current.CancellationToken)),
            await harness.RunAsync(commands => commands.IssueAsync(early.ItemId, TestContext.Current.CancellationToken)),
            await harness.RunAsync(commands => commands.IssueAsync(mixed.ItemId, TestContext.Current.CancellationToken)),
        };

        // Assert
        Assert.All(results, result => Assert.False(result.Succeeded));
        Assert.Contains("adds up to 80.00", results[0].Errors[0], StringComparison.Ordinal);
    }

    [Fact]
    public async Task VoidingAScheduledInvoice_CancelsItsPayments()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync(configureServices: services => services.AddScoped<IInstallmentPlanService, FakeSchedulePlanService>());
        var draft = await harness.CreateDraftAsync(invoice => invoice.Schedule = [new() { DueDate = _today.AddDays(10), Amount = 60m }, new() { DueDate = _today.AddDays(20), Amount = 40m }]);
        await harness.RunAsync(commands => commands.IssueAsync(draft.ItemId, TestContext.Current.CancellationToken));

        // Act: a write-off is refused (the payments carry the debt), then the invoice is voided.
        var writeOff = await harness.RunAsync(commands => commands.WriteOffAsync(draft.ItemId, "Never paid", TestContext.Current.CancellationToken));
        var voided = await harness.RunAsync(commands => commands.VoidAsync(draft.ItemId, "Billed twice", TestContext.Current.CancellationToken));

        // Assert
        Assert.False(writeOff.Succeeded);
        Assert.True(voided.Succeeded, string.Join(" ", voided.Errors));
        var invoice = await harness.FindInvoiceAsync(draft.ItemId);
        Assert.Equal(InvoiceStatus.Void, invoice.Status);
        Assert.All(invoice.Schedule, part => Assert.Equal(TransactionStatus.Canceled, harness.FindTransactionAsync(part.TransactionId).GetAwaiter().GetResult().Status));
    }

    [Fact]
    public async Task AnAutomaticallyChargedSchedule_ThatCannotBeSet_IsChargedAsOneInvoice()
    {
        // Arrange: the account keeps a payment method, but the schedule is refused.
        var plans = new FailingPlanService { Refusal = (nameof(CreateInstallmentScheduleRequest.Payments), "The payments do not add up.") };
        await using var harness = await InvoicingTestHarness.CreateAsync(configureServices: services => services.AddScoped<IInstallmentPlanService>(_ => plans));
        KeepAccountsDefault(harness);

        // Act
        var invoice = await IssueScheduledAsync(harness);

        // Assert: the whole invoice is due on the last date agreed, when it is charged, and is not sent for the customer to pay.
        Assert.Null(invoice.InstallmentPlanId);
        var transaction = await harness.FindTransactionAsync(invoice.TransactionId);
        Assert.Equal(100m, transaction.OutstandingAmount);
        Assert.NotNull(transaction.AutoCharge);
        Assert.Equal(_today.AddDays(20), DateOnly.FromDateTime(transaction.AutoCharge.NextAttemptUtc));
        Assert.Contains("1881", transaction.AutoCollection.PaymentMethodDescription, StringComparison.Ordinal);
        Assert.Empty(harness.Emails);
    }

    [Fact]
    public async Task AnAutomaticallyChargedSchedule_WhosePlanServiceFails_IsSent_WhenNothingCanBeCharged()
    {
        // Arrange: setting the schedule throws, and the account keeps no payment method.
        var plans = new FailingPlanService { Throws = true };
        await using var harness = await InvoicingTestHarness.CreateAsync(configureServices: services => services.AddScoped<IInstallmentPlanService>(_ => plans));

        // Act
        var invoice = await IssueScheduledAsync(harness);

        // Assert
        Assert.Empty(harness.ChargedCards);
        Assert.Contains("ap@fabrikam.example", Assert.Single(harness.Emails).Email.To);
        Assert.Equal((InvoiceStatus.Open, 100m), (invoice.Status, invoice.AmountDue));
    }

    [Fact]
    public async Task AnAutomaticallyChargedSchedule_WithNoPaymentMethodToCharge_KeepsItsDates_AndIsSent()
    {
        // Arrange: only charging it is refused.
        await using var harness = await InvoicingTestHarness.CreateAsync(configureServices: services => services.AddScoped<IInstallmentPlanService>(provider => new FailingPlanService
        {
            Refusal = (nameof(CreateInstallmentScheduleRequest.CollectionMethod), "The payer keeps no payment method."),
            RefusesOnlyCharging = true,
            Inner = new FakeSchedulePlanService(provider.GetRequiredService<ITransactionManager>()),
        }));

        // Act
        var invoice = await IssueScheduledAsync(harness);

        // Assert: the payments keep the dates agreed and are paid by the customer, who gets the invoice.
        Assert.False(string.IsNullOrEmpty(invoice.InstallmentPlanId));
        Assert.All(invoice.Schedule, part => Assert.False(string.IsNullOrEmpty(part.TransactionId)));
        Assert.Empty(harness.ChargedCards);
        Assert.Contains("ap@fabrikam.example", Assert.Single(harness.Emails).Email.To);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AScheduleSavedJustBeforeAFailure_IsStillLinkedToItsInvoice_WhichIsSentOnce(bool planServiceFails)
    {
        // Arrange: nothing can be charged, so the payments are invoiced. The plan is saved, then either the plan service
        // fails or someone else changes the invoice while its plan is recorded on it.
        var store = new InMemoryInstallmentPlanStore();
        var locks = new RecordingLock();
        SavingPlanService service = null;
        await using var harness = await InvoicingTestHarness.CreateAsync(configureServices: services =>
        {
            services.AddSingleton<IInstallmentPlanStore>(store);
            services.AddSingleton<IDistributedLock>(locks);
            services.AddScoped<IInstallmentPlanService>(provider => service = new SavingPlanService(provider, store) { FailsAfterSaving = planServiceFails });
            services.AddScoped(provider => FailingInvoiceStore.Create(
                ActivatorUtilities.CreateInstance<InvoiceStore>(provider),
                () => !planServiceFails && service is { HasSaved: true, HasFailed: false } && (service.HasFailed = true)));
        });

        // Act
        var invoice = await IssueScheduledAsync(harness);

        // Assert: one plan, linked, and the invoice keeps the payments' dates and goes out once.
        var plan = Assert.Single(store.Plans);
        Assert.True(service.HasFailed);
        Assert.Equal(plan.ItemId, invoice.InstallmentPlanId);
        Assert.Equal(plan.Payments.Select(payment => payment.TransactionId), invoice.Schedule.Select(part => part.TransactionId));
        Assert.Single(invoice.History, entry => entry.Message?.Contains("split into 2 payments", StringComparison.Ordinal) == true);
        Assert.Empty(harness.ChargedCards);
        Assert.Contains("ap@fabrikam.example", Assert.Single(harness.Emails).Email.To);

        // The new unit of work never waited for the lock the issue command holds.
        Assert.Empty(locks.Refused);
    }

    [Fact]
    public async Task ADraftPlanOfACustomersCheckout_IsNotTakenForTheInvoicesSchedule()
    {
        // Arrange: a plan waiting for a first payment at checkout replaces nothing yet, so the schedule can't be set.
        var store = new InMemoryInstallmentPlanStore();
        var plans = new FailingPlanService { Refusal = (nameof(CreateInstallmentScheduleRequest.TransactionId), "This balance is already being paid in installments.") };
        plans.OnCreate = transactionId => store.CreateAsync(new InstallmentPlan { ItemId = "draft-plan", SourceTransactionId = transactionId, Status = InstallmentPlanStatus.Draft }, TestContext.Current.CancellationToken).AsTask();
        await using var harness = await InvoicingTestHarness.CreateAsync(configureServices: services =>
        {
            services.AddSingleton<IInstallmentPlanStore>(store);
            services.AddScoped<IInstallmentPlanService>(_ => plans);
        });

        // Act
        var invoice = await IssueScheduledAsync(harness);

        // Assert: the whole invoice is owed, and sent.
        Assert.Single(store.Plans);
        Assert.Null(invoice.InstallmentPlanId);
        Assert.Single(harness.Emails);
    }

    private static readonly PartyRef _account = new(PartyKinds.Account, "account-9");

    private static void KeepAccountsDefault(InvoicingTestHarness harness)
        => harness.SavedCards
            .Setup(store => store.GetDefaultAsync(_account, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CustomerPaymentMethod
            {
                ItemId = "account-card",
                Owner = _account,
                PaymentMethod = new SavedPaymentMethod { ProviderKey = "test", Brand = "visa", Last4 = "1881" },
                IsDefault = true,
            });

    private static async Task<Invoice> IssueScheduledAsync(InvoicingTestHarness harness)
    {
        var draft = await harness.CreateDraftAsync(invoice =>
        {
            invoice.AutoCharge = true;
            invoice.BillTo = new DocumentParty
            {
                Party = _account,
                Contact = new ContactInfo { Name = "Fabrikam Ltd.", Email = "ap@fabrikam.example" },
            };
            invoice.Schedule = [new() { DueDate = _today.AddDays(10), Amount = 60m }, new() { DueDate = _today.AddDays(20), Amount = 40m }];
        });
        var issued = await harness.RunAsync(commands => commands.IssueAsync(draft.ItemId, TestContext.Current.CancellationToken));

        Assert.True(issued.Succeeded, string.Join(" ", issued.Errors));

        return await harness.FindInvoiceAsync(draft.ItemId);
    }

    /// <summary>
    /// Refuses a schedule, or fails to answer.
    /// </summary>
    private sealed class FailingPlanService : IInstallmentPlanService
    {
        public (string Key, string Message) Refusal { get; init; }

        public bool RefusesOnlyCharging { get; init; }

        public bool Throws { get; init; }

        public FakeSchedulePlanService Inner { get; init; }

        public Func<string, Task> OnCreate { get; set; }

        public async Task<InstallmentPlanResult> CreateScheduleAsync(CreateInstallmentScheduleRequest request, CancellationToken cancellationToken = default)
        {
            if (Throws)
            {
                throw new InvalidOperationException("The database was not reachable.");
            }

            if (OnCreate is not null)
            {
                await OnCreate(request.TransactionId);
            }

            return RefusesOnlyCharging && request.CollectionMethod == InstallmentCollectionMethod.Invoice
                ? await Inner.CreateScheduleAsync(request, cancellationToken)
                : new InstallmentPlanResult().Fail(Refusal.Key, Refusal.Message);
        }

        public Task<InstallmentPlanResult> CancelAsync(string planId, string reason, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<InstallmentPlanResult> CreateAsync(CreateInstallmentPlanRequest request, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<InstallmentPlanResult> CreateFromTransactionAsync(CreateInstallmentPlanFromTransactionRequest request, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<InstallmentPlanResult> ActivateAsync(string planId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<InstallmentPlanResult> ChargeAsync(string planId, int paymentNumber, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<InstallmentPlanResult> ProcessAsync(string planId, bool waitForLock = true, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    /// <summary>
    /// Makes an invoiced schedule and saves it, as the installment plan service does, then may fail.
    /// </summary>
    private sealed class SavingPlanService : IInstallmentPlanService
    {
        private readonly IServiceProvider _services;
        private readonly InMemoryInstallmentPlanStore _store;

        public SavingPlanService(IServiceProvider services, InMemoryInstallmentPlanStore store)
        {
            _services = services;
            _store = store;
        }

        public bool FailsAfterSaving { get; init; }

        public bool HasSaved { get; private set; }

        public bool HasFailed { get; set; }

        public async Task<InstallmentPlanResult> CreateScheduleAsync(CreateInstallmentScheduleRequest request, CancellationToken cancellationToken = default)
        {
            if (request.CollectionMethod == InstallmentCollectionMethod.AutoCharge)
            {
                return new InstallmentPlanResult().Fail(nameof(request.CollectionMethod), "The payer keeps no payment method.");
            }

            var created = await new FakeSchedulePlanService(_services.GetRequiredService<ITransactionManager>()).CreateScheduleAsync(request, cancellationToken);
            created.Plan.SourceTransactionId = request.TransactionId;
            created.Plan.CollectionMethod = request.CollectionMethod;
            await _store.CreateAsync(created.Plan, cancellationToken);
            await _services.GetRequiredService<ISession>().SaveChangesAsync(cancellationToken);
            HasSaved = true;

            if (FailsAfterSaving)
            {
                HasFailed = true;

                throw new InvalidOperationException("The connection was lost after the save.");
            }

            return created;
        }

        public Task<InstallmentPlanResult> CancelAsync(string planId, string reason, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<InstallmentPlanResult> CreateAsync(CreateInstallmentPlanRequest request, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<InstallmentPlanResult> CreateFromTransactionAsync(CreateInstallmentPlanFromTransactionRequest request, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<InstallmentPlanResult> ActivateAsync(string planId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<InstallmentPlanResult> ChargeAsync(string planId, int paymentNumber, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<InstallmentPlanResult> ProcessAsync(string planId, bool waitForLock = true, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    /// <summary>
    /// The invoice store, whose updates fail when the test says so, as when someone else changed the invoice first.
    /// </summary>
    public class FailingInvoiceStore : DispatchProxy
    {
        private IInvoiceStore _inner;
        private Func<bool> _fails;

        public static IInvoiceStore Create(IInvoiceStore inner, Func<bool> fails)
        {
            var store = Create<IInvoiceStore, FailingInvoiceStore>();
            var proxy = (FailingInvoiceStore)(object)store;
            proxy._inner = inner;
            proxy._fails = fails;

            return store;
        }

        protected override object Invoke(MethodInfo targetMethod, object[] args)
        {
            if (targetMethod.Name == nameof(IInvoiceStore.UpdateAsync) && _fails())
            {
                throw new InvalidOperationException("Someone else changed the invoice first.");
            }

            return targetMethod.Invoke(_inner, args);
        }
    }

    /// <summary>
    /// A lock in this process that keeps the keys it could not give.
    /// </summary>
    private sealed class RecordingLock : IDistributedLock
    {
        private readonly LocalLock _inner = new(NullLogger<LocalLock>.Instance);

        public ConcurrentQueue<string> Refused { get; } = new();

        public Task<ILocker> AcquireLockAsync(string key, TimeSpan? expiration = null)
            => _inner.AcquireLockAsync(key, expiration);

        public async Task<(ILocker locker, bool locked)> TryAcquireLockAsync(string key, TimeSpan timeout, TimeSpan? expiration = null)
        {
            var result = await _inner.TryAcquireLockAsync(key, timeout, expiration);

            if (!result.locked)
            {
                Refused.Enqueue(key);
            }

            return result;
        }

        public Task<bool> IsLockAcquiredAsync(string key)
            => _inner.IsLockAcquiredAsync(key);
    }

    /// <summary>
    /// Splits a balance into its scheduled payments on the ledger as the installment plan service does (its own tests
    /// cover the service itself), and cancels them.
    /// </summary>
    private sealed class FakeSchedulePlanService : IInstallmentPlanService
    {
        private static readonly Dictionary<string, List<string>> _plans = [];

        private readonly ITransactionManager _transactions;

        public FakeSchedulePlanService(ITransactionManager transactions)
        {
            _transactions = transactions;
        }

        public async Task<InstallmentPlanResult> CreateScheduleAsync(CreateInstallmentScheduleRequest request, CancellationToken cancellationToken = default)
        {
            var source = await _transactions.FindByIdAsync(request.TransactionId, cancellationToken);
            var plan = new InstallmentPlan { ItemId = Guid.NewGuid().ToString("N"), ReferenceType = source.ReferenceType, ReferenceId = source.ReferenceId, Status = InstallmentPlanStatus.Active };
            var ids = new List<string>();

            for (var i = 0; i < request.Payments.Count; i++)
            {
                var payment = await _transactions.NewAsync(cancellationToken: cancellationToken);
                payment.Title = $"Payment {i + 1}";
                payment.OwnerId = source.OwnerId;
                payment.OwnerKind = source.OwnerKind;
                payment.ReferenceType = "InstallmentPlan";
                payment.ReferenceId = plan.ItemId;
                payment.ParentReferenceType = source.ReferenceType;
                payment.ParentReferenceId = source.ReferenceId;
                payment.Currency = source.Currency;
                payment.Amount = request.Payments[i].Amount;
                payment.TotalAmount = request.Payments[i].Amount;
                payment.Status = TransactionStatus.Outstanding;
                payment.DueUtc = request.Payments[i].DueUtc;
                await _transactions.CreateAsync(payment, cancellationToken: cancellationToken);

                plan.Payments.Add(new InstallmentPlanPayment { Number = i + 1, Amount = request.Payments[i].Amount, DueUtc = request.Payments[i].DueUtc, TransactionId = payment.ItemId });
                ids.Add(payment.ItemId);
            }

            source.Status = TransactionStatus.Canceled;
            source.Events.Add(new TransactionEvent { Id = Guid.NewGuid().ToString("N"), Type = TransactionEventType.Canceled, CreatedUtc = InvoicingTestHarness.Now, Reason = "Split into payments" });
            await _transactions.UpdateAsync(source, cancellationToken: cancellationToken);
            _plans[plan.ItemId] = ids;

            return InstallmentPlanResult.Success(plan);
        }

        public async Task<InstallmentPlanResult> CancelAsync(string planId, string reason, CancellationToken cancellationToken = default)
        {
            foreach (var id in _plans[planId])
            {
                var payment = await _transactions.FindByIdAsync(id, cancellationToken);
                payment.Status = TransactionStatus.Canceled;
                await _transactions.UpdateAsync(payment, cancellationToken: cancellationToken);
            }

            return InstallmentPlanResult.Success(new InstallmentPlan { ItemId = planId });
        }

        public Task<InstallmentPlanResult> CreateAsync(CreateInstallmentPlanRequest request, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<InstallmentPlanResult> CreateFromTransactionAsync(CreateInstallmentPlanFromTransactionRequest request, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<InstallmentPlanResult> ActivateAsync(string planId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<InstallmentPlanResult> ChargeAsync(string planId, int paymentNumber, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<InstallmentPlanResult> ProcessAsync(string planId, bool waitForLock = true, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
