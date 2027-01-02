using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Core.Services;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Customers.Models;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.Subscriptions.Core;
using CrestApps.OrchardCore.Subscriptions.Core.Handlers;
using CrestApps.OrchardCore.Subscriptions.Core.Models;
using CrestApps.OrchardCore.Subscriptions.Core.Indexes;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Migrations;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Tests.Checkout;
using CrestApps.OrchardCore.Tests.Checkout.Fakes;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Subscriptions.Fakes;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Tests.Transactions;
using CrestApps.OrchardCore.Tests.Utilities;
using CrestApps.OrchardCore.Transactions;
using CrestApps.OrchardCore.Transactions.Core.Indexes;
using CrestApps.OrchardCore.Transactions.Core.Services;
using CrestApps.OrchardCore.Transactions.Migrations;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Email;
using OrchardCore.Entities;
using OrchardCore.Locking;
using OrchardCore.Notifications;
using OrchardCore.Users;
using OrchardCore.Users.Models;
using OrchardCore.Users.Services;
using Xunit;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Subscriptions;

/// <summary>
/// An installment plan takes real money on a schedule, without the customer present. These cover the whole life of
/// a plan: what a valid plan is, starting the schedule only once the down payment is in, charging each payment once,
/// what happens to a declined card, and handing a payment to the customer when the card cannot be charged.
/// </summary>
public sealed class DefaultInstallmentPlanServiceTests
{
    private const string CustomerId = "customer-1";
    private const string ProviderKey = "card";

    private static readonly DateTime _now = new(2027, 3, 10, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task CreateAsync_CreatesADraftWithItsDownPaymentAndACheckoutForTheCustomer()
    {
        // Arrange
        var context = new TestContextBuilder();
        var service = context.Build();

        // Act
        var result = await service.CreateAsync(CreateRequest(), TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded, string.Join(" ", result.Errors.Select(error => error.Value)));

        var plan = result.Plan;

        Assert.Equal(InstallmentPlanStatus.Draft, plan.Status);
        Assert.Equal(CustomerId, plan.OwnerId);
        Assert.Equal(7, plan.Payments.Count);
        Assert.Equal(1200m, plan.Payments.Sum(payment => payment.Amount));

        var downPaymentTransaction = Assert.Single(context.Transactions.Transactions);

        Assert.Equal(plan.Payments[0].TransactionId, downPaymentTransaction.ItemId);
        Assert.Equal(TransactionStatus.Outstanding, downPaymentTransaction.Status);
        Assert.Equal(300m, downPaymentTransaction.TotalAmount);
        Assert.Equal(SubscriptionConstants.InstallmentPlans.TransactionSource, downPaymentTransaction.Source);
        Assert.Equal(SubscriptionConstants.InstallmentPlans.ReferenceType, downPaymentTransaction.ReferenceType);
        Assert.Equal(plan.ItemId, downPaymentTransaction.ReferenceId);

        var started = Assert.Single(context.Engine.Started);

        Assert.Equal(TransactionsConstants.ReferenceTypes.Transaction, started.ReferenceType);
        Assert.Equal(downPaymentTransaction.ItemId, started.ReferenceId);
        Assert.Equal(CustomerId, started.OwnerId);
        Assert.Equal(plan.DownPaymentSessionId, (await context.Engine.Sessions.GetByReferenceAsync(started.ReferenceType, started.ReferenceId, cancellationToken: TestContext.Current.CancellationToken)).SessionId);
    }

    [Theory]
    [InlineData(1200, 1200, 6, nameof(CreateInstallmentPlanRequest.DownPaymentAmount))]
    [InlineData(1200, -1, 6, nameof(CreateInstallmentPlanRequest.DownPaymentAmount))]
    [InlineData(1200, 300, 0, nameof(CreateInstallmentPlanRequest.InstallmentCount))]
    [InlineData(0, 300, 6, nameof(CreateInstallmentPlanRequest.TotalAmount))]
    public async Task CreateAsync_RejectsAPlanThatDoesNotAddUp(decimal total, decimal downPayment, int count, string member)
    {
        // Arrange
        var context = new TestContextBuilder();
        var request = CreateRequest();
        request.TotalAmount = total;
        request.DownPaymentAmount = downPayment;
        request.InstallmentCount = count;

        // Act
        var result = await context.Build().CreateAsync(request, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.Succeeded);
        Assert.Contains(result.Errors, error => error.Key == member);
        Assert.Empty(context.Transactions.Transactions);
        Assert.Empty(context.Engine.Started);
    }

    [Fact]
    public async Task CreateAsync_RejectsAFirstPaymentDueToday()
    {
        // Arrange
        var context = new TestContextBuilder();
        var request = CreateRequest();
        request.FirstDueUtc = _now.Date;

        // Act
        var result = await context.Build().CreateAsync(request, TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains(result.Errors, error => error.Key == nameof(CreateInstallmentPlanRequest.FirstDueUtc));
    }

    [Fact]
    public async Task CreateAsync_WithoutAProviderThatCanKeepACard_RefusesThePlan()
    {
        // Arrange
        var context = new TestContextBuilder { HasCardProvider = false };

        // Act
        var result = await context.Build().CreateAsync(CreateRequest(), TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.Succeeded);
        Assert.Empty(context.Engine.Started);
    }

    [Fact]
    public async Task CreateAsync_ForANewCustomer_CreatesTheirAccountWithoutAPassword()
    {
        // Arrange
        var context = new TestContextBuilder();
        var request = CreateRequest();
        request.CustomerUserId = null;
        request.NewCustomerName = "Jane Doe";
        request.NewCustomerEmail = "jane@example.com";

        // Act
        var result = await context.Build().CreateAsync(request, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded, string.Join(" ", result.Errors.Select(error => error.Value)));
        context.UserManager.Verify(manager => manager.CreateAsync(It.Is<IUser>(user => ((User)user).Email == "jane@example.com")), Times.Once);
        Assert.Equal("Jane Doe", result.Plan.CustomerName);
        Assert.Equal("jane@example.com", result.Plan.CustomerEmail);
    }

    [Fact]
    public async Task CreateAsync_ForANewCustomer_GivesThemAUserNameTheSiteAccepts()
    {
        // Arrange
        // Found live: a site that allows only letters and digits in a user name refused the email as one.
        var context = new TestContextBuilder();
        var service = context.Build();
        context.UserManager.Object.Options.User.AllowedUserNameCharacters = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";
        context.UserManager.Setup(manager => manager.FindByNameAsync("janedoe")).ReturnsAsync(new User { UserId = "taken" });

        var request = CreateRequest();
        request.CustomerUserId = null;
        request.NewCustomerName = "Jane Doe";
        request.NewCustomerEmail = "jane.doe@example.com";

        // Act
        var result = await service.CreateAsync(request, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded, string.Join(" ", result.Errors.Select(error => error.Value)));
        context.UserManager.Verify(manager => manager.CreateAsync(It.Is<IUser>(user => user.UserName == "janedoe2")), Times.Once);
    }

    [Fact]
    public async Task CreateAsync_ForAnEmailAlreadyInUse_AsksForTheExistingCustomer()
    {
        // Arrange
        var context = new TestContextBuilder();
        context.UserManager.Setup(manager => manager.FindByEmailAsync("taken@example.com")).ReturnsAsync(new User { UserId = "someone" });

        var request = CreateRequest();
        request.CustomerUserId = null;
        request.NewCustomerName = "Taken";
        request.NewCustomerEmail = "taken@example.com";

        // Act
        var result = await context.Build().CreateAsync(request, TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains(result.Errors, error => error.Key == nameof(CreateInstallmentPlanRequest.NewCustomerEmail));
        context.UserManager.Verify(manager => manager.CreateAsync(It.IsAny<IUser>()), Times.Never);
    }

    [Fact]
    public async Task ActivateAsync_BeforeTheDownPaymentIsIn_SchedulesNothing()
    {
        // Arrange
        var context = new TestContextBuilder();
        var service = context.Build();
        var plan = (await service.CreateAsync(CreateRequest(), TestContext.Current.CancellationToken)).Plan;

        // Act
        var result = await service.ActivateAsync(plan.ItemId, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.Succeeded);
        Assert.Equal(InstallmentPlanStatus.Draft, plan.Status);
        Assert.Single(context.Transactions.Transactions);
    }

    [Fact]
    public async Task ActivateAsync_AfterTheDownPayment_KeepsTheCardAndSchedulesEveryPayment()
    {
        // Arrange
        var context = new TestContextBuilder();
        var service = context.Build();
        var plan = await CreateAndPayDownPaymentAsync(context, service);

        // Act
        var result = await service.ActivateAsync(plan.ItemId, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded);
        Assert.Equal(InstallmentPlanStatus.Active, plan.Status);
        Assert.Equal("pm_saved", plan.PaymentMethod.PaymentMethodReference);
        Assert.Equal(InstallmentPaymentStatus.Paid, plan.DownPayment.Status);

        var scheduled = context.Transactions.Transactions.Where(transaction => transaction.ObligationId != "0").OrderBy(transaction => transaction.DueUtc).ToArray();

        Assert.Equal(6, scheduled.Length);
        Assert.All(scheduled, transaction =>
        {
            Assert.Equal(TransactionStatus.Pending, transaction.Status);
            Assert.Equal(150m, transaction.TotalAmount);
            Assert.Equal("Visa •••• 4242", transaction.AutoCollection?.PaymentMethodDescription);
        });
        Assert.Equal(new DateTime(2027, 4, 15), scheduled[0].DueUtc.Value.Date);
        Assert.Equal(new DateTime(2027, 9, 15), scheduled[5].DueUtc.Value.Date);

        // Calling it again changes nothing.
        await service.ActivateAsync(plan.ItemId, TestContext.Current.CancellationToken);

        Assert.Equal(7, context.Transactions.Transactions.Count);
    }

    [Fact]
    public async Task ActivateAsync_WhenTheCardWasNotKept_InvoicesTheScheduleInstead()
    {
        // Arrange
        var context = new TestContextBuilder { KeptCard = null };
        var service = context.Build();
        var plan = await CreateAndPayDownPaymentAsync(context, service);

        // Act
        await service.ActivateAsync(plan.ItemId, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(InstallmentPlanStatus.Active, plan.Status);
        Assert.Equal(InstallmentCollectionMethod.Invoice, plan.CollectionMethod);
        Assert.All(context.Transactions.Transactions.Where(transaction => transaction.ObligationId != "0"), transaction => Assert.Null(transaction.AutoCollection));
    }

    [Fact]
    public async Task ActivateAsync_HandsEachPaymentToTheSavedCardChargeService_OnItsDueDate()
    {
        // Arrange
        var context = new TestContextBuilder();
        var service = context.Build();
        var plan = await CreateActivePlanAsync(context, service);

        context.Clock.UtcNow = plan.Payments[1].DueUtc.AddHours(1);

        // Act: the plan's sweep on the first due date.
        await service.ProcessAsync(plan.ItemId, cancellationToken: TestContext.Current.CancellationToken);

        // Assert: each payment carries its charge (the card the down payment kept, on its due date, retried on the plan
        // settings' days), and the plan charges nothing itself: the saved card charge service does.
        foreach (var payment in plan.Payments.Where(payment => payment.Number > 0))
        {
            var charge = (await context.Transactions.FindByIdAsync(payment.TransactionId, TestContext.Current.CancellationToken)).AutoCharge;

            Assert.Equal((plan.DownPaymentSessionId, (string)null, payment.DueUtc), (charge.SourceSessionId, charge.SavedPaymentMethodId, charge.NextAttemptUtc));
            Assert.Equal([1, 3, 5], charge.RetryDays);
        }

        Assert.Single(context.Engine.Begun);
        Assert.Empty(context.Charges.Charged);
        Assert.Equal(InstallmentPaymentStatus.Scheduled, plan.Payments[1].Status);
    }

    [Fact]
    public async Task ProcessAsync_ForADuePaymentWithoutItsCharge_HandsItToTheSavedCardChargeService()
    {
        // Arrange: a payment of a plan that started before the service charged plans: declined once, retried tomorrow.
        var context = new TestContextBuilder();
        var service = context.Build();
        var plan = await CreateActivePlanAsync(context, service);
        var payment = plan.Payments[1];
        var transaction = await context.Transactions.FindByIdAsync(payment.TransactionId, TestContext.Current.CancellationToken);

        transaction.AutoCharge = null;
        transaction.Status = TransactionStatus.Failed;
        payment.Status = InstallmentPaymentStatus.Failed;
        payment.ChargeAttempts = 1;
        payment.LastFailureMessage = "Declined.";
        payment.NextChargeAttemptUtc = payment.DueUtc.AddDays(1);
        context.Clock.UtcNow = payment.DueUtc.AddHours(2);

        // Act
        await service.ProcessAsync(plan.ItemId, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.NotNull(transaction.AutoCharge);
        Assert.Equal((1, payment.DueUtc.AddDays(1), "Declined.", plan.DownPaymentSessionId), (transaction.AutoCharge.Attempts, transaction.AutoCharge.NextAttemptUtc, transaction.AutoCharge.LastFailure, transaction.AutoCharge.SourceSessionId));
    }

    [Fact]
    public async Task ProcessAsync_ForAPaymentWhoseChargeStaffCanceled_HandsItToTheCustomerWhenDue()
    {
        // Arrange: staff canceled the payment's charge on its transaction (the saved card charge service's CancelAsync).
        var context = new TestContextBuilder();
        var service = context.Build();
        var plan = await CreateActivePlanAsync(context, service);
        var payment = plan.Payments[1];
        var transaction = await context.Transactions.FindByIdAsync(payment.TransactionId, TestContext.Current.CancellationToken);

        transaction.AutoCharge = null;
        transaction.AutoCollection = null;
        context.Clock.UtcNow = payment.DueUtc.AddHours(1);

        // Act
        await service.ProcessAsync(plan.ItemId, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(transaction.AutoCharge);
        Assert.Equal(TransactionStatus.Outstanding, transaction.Status);
        Assert.Equal(InstallmentPaymentStatus.Due, payment.Status);
    }

    [Fact]
    public async Task ADeclinedCharge_IsRecordedWithItsRetry_MarksThePlanPastDue_AndTellsTheCustomer()
    {
        // Arrange
        var context = new TestContextBuilder();
        var service = context.Build();
        var plan = await CreateActivePlanAsync(context, service);
        var payment = plan.Payments[1];
        var transaction = await context.Transactions.FindByIdAsync(payment.TransactionId, TestContext.Current.CancellationToken);

        context.Clock.UtcNow = payment.DueUtc.AddHours(1);
        context.TransactionEvents.StatusChanges.Clear();

        // Act: the saved card charge service declined the charge and retries it tomorrow.
        await context.DeclineAsync(transaction, "Your card has insufficient funds.");

        // Assert
        Assert.Equal(InstallmentPaymentStatus.Failed, payment.Status);
        Assert.Equal(1, payment.ChargeAttempts);
        Assert.Equal("Your card has insufficient funds.", payment.LastFailureMessage);
        Assert.Equal(context.Clock.UtcNow.AddDays(1), payment.NextChargeAttemptUtc);
        Assert.Equal(InstallmentPlanStatus.PastDue, plan.Status);
        Assert.Equal(TransactionStatus.Failed, transaction.Status);
        Assert.Equal([(transaction.ItemId, TransactionStatus.Pending, TransactionStatus.Failed)], context.TransactionEvents.StatusChanges);
        context.Notifications.Verify(
            notifications => notifications.SendAsync(It.IsAny<object>(), It.Is<INotificationMessage>(message => message.Subject.Contains("could not take", StringComparison.OrdinalIgnoreCase)), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task AnAbandonedCharge_HandsThePaymentToTheCustomer()
    {
        // Arrange
        var context = new TestContextBuilder { Settings = new InstallmentPlanSettings { RetryDays = [1] } };
        var service = context.Build();
        var plan = await CreateActivePlanAsync(context, service);
        var payment = plan.Payments[1];
        var transaction = await context.Transactions.FindByIdAsync(payment.TransactionId, TestContext.Current.CancellationToken);

        context.Clock.UtcNow = payment.DueUtc.AddHours(1);
        await context.DeclineAsync(transaction, "Declined.");
        context.Clock.UtcNow = context.Clock.UtcNow.AddDays(1).AddMinutes(1);

        // Act: the retry is declined too, and no retry is left.
        await context.DeclineAsync(transaction, "Declined.");

        // Assert
        Assert.Equal(2, payment.ChargeAttempts);
        Assert.Equal(InstallmentPaymentStatus.Failed, payment.Status);
        Assert.Null(payment.NextChargeAttemptUtc);
        Assert.Equal(TransactionStatus.Outstanding, transaction.Status);
        Assert.Null(transaction.AutoCollection);
        Assert.Equal(InstallmentPlanStatus.PastDue, plan.Status);
        context.Notifications.Verify(
            notifications => notifications.SendAsync(It.IsAny<object>(), It.Is<INotificationMessage>(message => message.Subject.Contains("overdue", StringComparison.OrdinalIgnoreCase)), It.IsAny<CancellationToken>()),
            Times.Once);

        // A payment handed to the customer is not given a charge again by the schedule.
        context.Clock.UtcNow = context.Clock.UtcNow.AddDays(10);
        await service.ProcessAsync(plan.ItemId, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Null(transaction.AutoCharge);
    }

    [Fact]
    public async Task ProcessAsync_ForAnInvoicedPlan_AsksTheCustomerToPayOnTheDueDate()
    {
        // Arrange
        var context = new TestContextBuilder();
        var service = context.Build();
        var plan = await CreateActivePlanAsync(context, service, InstallmentCollectionMethod.Invoice);

        context.Clock.UtcNow = plan.Payments[1].DueUtc.AddHours(1);

        // Act
        await service.ProcessAsync(plan.ItemId, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        var transaction = await context.Transactions.FindByIdAsync(plan.Payments[1].TransactionId, TestContext.Current.CancellationToken);

        Assert.Equal(TransactionStatus.Outstanding, transaction.Status);
        Assert.Equal(InstallmentPaymentStatus.Due, plan.Payments[1].Status);
        Assert.Equal(InstallmentPlanStatus.Active, plan.Status);
        Assert.Single(context.Engine.Begun);

        // Unpaid the next day, the plan is behind.
        context.Clock.UtcNow = context.Clock.UtcNow.AddDays(1);
        await service.ProcessAsync(plan.ItemId, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(InstallmentPlanStatus.PastDue, plan.Status);
    }

    [Fact]
    public async Task ProcessAsync_WhenEveryPaymentIsReceived_CompletesThePlan()
    {
        // Arrange
        var context = new TestContextBuilder();
        var service = context.Build();
        var plan = await CreateActivePlanAsync(context, service, InstallmentCollectionMethod.Invoice);

        foreach (var transaction in context.Transactions.Transactions)
        {
            transaction.AmountPaid = transaction.TotalAmount;
            transaction.Status = TransactionStatus.Paid;
        }

        // Act
        await service.ProcessAsync(plan.ItemId, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(InstallmentPlanStatus.Completed, plan.Status);
        Assert.NotNull(plan.CompletedUtc);
        Assert.Equal(0m, plan.AmountOutstanding);
        Assert.Equal(plan.TotalAmount, plan.AmountPaid);
    }

    [Fact]
    public async Task ChargeAsync_ChargesThroughTheSavedCardChargeService_AndReportsWhyItWasDeclined()
    {
        // Arrange
        var context = new TestContextBuilder();
        var service = context.Build();
        var plan = await CreateActivePlanAsync(context, service);
        var payment = plan.Payments[3];

        context.Charges.OnCharge = transaction => context.DeclineAsync(transaction, "Your card was declined.");
        context.Clock.UtcNow = payment.DueUtc.AddHours(1);

        // Act
        var result = await service.ChargeAsync(plan.ItemId, 3, TestContext.Current.CancellationToken);

        // Assert: one of the payment's charges, so its retries go on as scheduled.
        Assert.False(result.Succeeded);
        Assert.Contains(result.Errors, error => error.Value == "Your card was declined.");
        Assert.Equal([payment.TransactionId], context.Charges.Charged);
        Assert.Equal(InstallmentPaymentStatus.Failed, payment.Status);
        Assert.Equal(context.Clock.UtcNow.AddDays(1), payment.NextChargeAttemptUtc);
        context.Notifications.Verify(
            notifications => notifications.SendAsync(It.IsAny<object>(), It.Is<INotificationMessage>(message => message.Subject.Contains("could not take", StringComparison.OrdinalIgnoreCase)), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task ChargeAsync_WhenAnEarlyChargeIsDeclined_PutsThePaymentBackOnItsDueDate()
    {
        // Arrange
        var context = new TestContextBuilder();
        var service = context.Build();
        var plan = await CreateActivePlanAsync(context, service);
        var payment = plan.Payments[1];

        context.Charges.OnCharge = transaction => context.DeclineAsync(transaction, "Your card was declined.");

        // Act
        var result = await service.ChargeAsync(plan.ItemId, payment.Number, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.Succeeded);
        Assert.Equal(InstallmentPaymentStatus.Scheduled, payment.Status);
        Assert.Equal("Your card was declined.", payment.LastFailureMessage);
        Assert.Equal(0, payment.ChargeAttempts);
        Assert.Equal(InstallmentPlanStatus.Active, plan.Status);

        var rescheduled = context.Charges.Scheduled.Last();
        var charge = (await context.Transactions.FindByIdAsync(payment.TransactionId, TestContext.Current.CancellationToken)).AutoCharge;

        Assert.Equal((payment.TransactionId, payment.DueUtc, plan.DownPaymentSessionId), (rescheduled.TransactionId, rescheduled.ChargeOnUtc, rescheduled.SourceSessionId));
        Assert.Equal([1, 3, 5], rescheduled.RetryDays);
        Assert.Equal((payment.DueUtc, 0), (charge.NextAttemptUtc, charge.Attempts));
    }

    [Fact]
    public async Task APaymentBeingProcessed_IsNotChargedAgain_AndKeepsThePlanOpen()
    {
        // Arrange: the bank is still settling the payment's charge.
        var context = new TestContextBuilder();
        var service = context.Build();
        var plan = await CreateActivePlanAsync(context, service);
        var payment = plan.Payments[1];
        var charge = (await context.Transactions.FindByIdAsync(payment.TransactionId, TestContext.Current.CancellationToken)).AutoCharge;

        charge.ProcessingAttemptId = "attempt-1";
        charge.ProcessingSinceUtc = payment.DueUtc;
        context.Clock.UtcNow = payment.DueUtc.AddDays(3);

        // Act
        var charged = await service.ChargeAsync(plan.ItemId, payment.Number, TestContext.Current.CancellationToken);
        var canceled = await service.CancelAsync(plan.ItemId, "Changed their mind", TestContext.Current.CancellationToken);
        await service.ProcessAsync(plan.ItemId, cancellationToken: TestContext.Current.CancellationToken);

        // Assert: its schedule is untouched, and the plan is neither behind nor canceled.
        Assert.False(charged.Succeeded);
        Assert.Contains(charged.Errors, error => error.Value.Contains("already being processed", StringComparison.Ordinal));
        Assert.False(canceled.Succeeded);
        Assert.Empty(context.Charges.Charged);
        Assert.Same(charge, (await context.Transactions.FindByIdAsync(payment.TransactionId, TestContext.Current.CancellationToken)).AutoCharge);
        Assert.Equal(InstallmentPlanStatus.Active, plan.Status);
    }

    [Fact]
    public async Task APaymentTheBankReturned_IsOwedAgain_AndReopensACompletedPlan()
    {
        // Arrange: every payment was received.
        var context = new TestContextBuilder();
        var service = context.Build();
        var plan = await CreateActivePlanAsync(context, service);

        foreach (var due in plan.Payments.Where(payment => payment.Number > 0).ToArray())
        {
            await service.ChargeAsync(plan.ItemId, due.Number, TestContext.Current.CancellationToken);
        }

        Assert.Equal(InstallmentPlanStatus.Completed, plan.Status);

        var last = plan.Payments[^1];
        var transaction = await context.Transactions.FindByIdAsync(last.TransactionId, TestContext.Current.CancellationToken);
        transaction.AmountPaid = 0m;
        transaction.Status = TransactionStatus.Outstanding;

        var handler = new InstallmentPlanAutoChargeHandler(service);
        var reversal = new TransactionEvent { Type = TransactionEventType.Reversed, Reason = "Insufficient funds" };

        // Act: told twice.
        await handler.PaymentReturnedAsync(transaction, reversal, new TransactionEvent(), TestContext.Current.CancellationToken);
        await handler.PaymentReturnedAsync(transaction, reversal, new TransactionEvent(), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((InstallmentPlanStatus.PastDue, (DateTime?)null), (plan.Status, plan.CompletedUtc));
        Assert.Equal((InstallmentPaymentStatus.Failed, (DateTime?)null, "Insufficient funds"), (last.Status, last.PaidUtc, last.LastFailureMessage));
        Assert.Null(last.NextChargeAttemptUtc);
        Assert.Single(plan.Events, entry => entry.Message.Contains("returned by the customer's bank", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ChargeAsync_BeforeTheDueDate_CollectsEarly()
    {
        // Arrange
        var context = new TestContextBuilder();
        var service = context.Build();
        var plan = await CreateActivePlanAsync(context, service);

        // Act
        var result = await service.ChargeAsync(plan.ItemId, 2, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded, string.Join(" ", result.Errors.Select(error => error.Value)));
        Assert.Equal([plan.Payments[2].TransactionId], context.Charges.Charged);
        Assert.Equal(InstallmentPaymentStatus.Paid, plan.Payments[2].Status);
        Assert.Equal(InstallmentPaymentStatus.Scheduled, plan.Payments[1].Status);
    }

    [Fact]
    public async Task ChargeAsync_BeforeTheDueDate_ForAPaymentHandedToTheCustomer_LeavesItWithTheCustomerWhenDeclined()
    {
        // Arrange: staff canceled the payment's charge before its due date, so the customer pays it.
        var context = new TestContextBuilder();
        var service = context.Build();
        var plan = await CreateActivePlanAsync(context, service);
        var payment = plan.Payments[1];
        var transaction = await context.Transactions.FindByIdAsync(payment.TransactionId, TestContext.Current.CancellationToken);

        transaction.AutoCharge = null;
        transaction.AutoCollection = null;
        transaction.Status = TransactionStatus.Outstanding;
        context.Charges.OnCharge = charged => context.DeclineAsync(charged, "Your card was declined.");

        // Act
        var result = await service.ChargeAsync(plan.ItemId, payment.Number, TestContext.Current.CancellationToken);

        // Assert: charged once, and not put back on the card's schedule.
        Assert.False(result.Succeeded);
        Assert.Empty(context.Charges.Scheduled);
        Assert.Null(transaction.AutoCharge);
        Assert.Equal(TransactionStatus.Outstanding, transaction.Status);
        Assert.Equal(InstallmentPaymentStatus.Failed, payment.Status);
    }

    [Fact]
    public async Task ChargeAsync_ForAPaymentHandedToTheCustomer_LeavesNoChargeBehind_WhenNothingWasCharged()
    {
        // Arrange: the customer has the pay link open, so the charge steps aside and would be made an hour later.
        const string Waiting = "The payer opened a payment of this balance a moment ago, so nothing was charged.";
        var context = new TestContextBuilder();
        var service = context.Build();
        var plan = await CreateActivePlanAsync(context, service);
        var payment = plan.Payments[1];
        var transaction = await context.Transactions.FindByIdAsync(payment.TransactionId, TestContext.Current.CancellationToken);

        transaction.AutoCharge = null;
        transaction.AutoCollection = null;
        transaction.Status = TransactionStatus.Outstanding;
        context.Clock.UtcNow = payment.DueUtc.AddHours(1);
        context.Charges.OnCharge = charged =>
        {
            charged.AutoCharge.LastFailure = Waiting;
            charged.AutoCharge.NextAttemptUtc = context.Clock.UtcNow.AddHours(1);

            return Task.FromResult(new SavedPaymentMethodChargeResult { Transaction = charged, ChargeStatus = SavedPaymentMethodChargeStatus.Failed, NextAttemptUtc = charged.AutoCharge.NextAttemptUtc });
        };

        // Act
        var result = await service.ChargeAsync(plan.ItemId, payment.Number, TestContext.Current.CancellationToken);

        // Assert: staff read that nothing was charged, and nothing is charged later either.
        Assert.False(result.Succeeded);
        Assert.Contains(result.Errors, error => error.Value == Waiting);
        Assert.Null(transaction.AutoCharge);
        Assert.Null(transaction.AutoCollection);
    }

    // Paid from the pay link, or canceled, while the charge waited for its turn: the charge service charges nothing and gives
    // no reason. Staff don't read that the card was charged.
    [Theory]
    [InlineData(TransactionStatus.Paid, true, InstallmentPaymentStatus.Paid)]
    [InlineData(TransactionStatus.Paid, false, InstallmentPaymentStatus.Paid)]
    [InlineData(TransactionStatus.Canceled, true, InstallmentPaymentStatus.Canceled)]
    public async Task ChargeAsync_WhenNothingIsOwedAnyMoreOnceItIsItsTurn_SaysSo(TransactionStatus status, bool isWithTheCustomer, InstallmentPaymentStatus expected)
    {
        // Arrange
        var context = new TestContextBuilder();
        var service = context.Build();
        var plan = await CreateActivePlanAsync(context, service);
        var payment = plan.Payments[1];
        var transaction = await context.Transactions.FindByIdAsync(payment.TransactionId, TestContext.Current.CancellationToken);

        if (isWithTheCustomer)
        {
            transaction.AutoCharge = null;
            transaction.AutoCollection = null;
        }

        transaction.Status = TransactionStatus.Outstanding;
        context.Clock.UtcNow = payment.DueUtc.AddHours(1);
        context.Charges.OnCharge = charged =>
        {
            charged.AutoCharge = null;
            charged.AmountPaid = status == TransactionStatus.Paid ? charged.TotalAmount : 0m;
            charged.Status = status;

            return Task.FromResult(new SavedPaymentMethodChargeResult { Transaction = charged });
        };

        // Act
        var result = await service.ChargeAsync(plan.ItemId, payment.Number, TestContext.Current.CancellationToken);

        // Assert: said as it is when it was paid before staff asked, and the plan knows at once.
        Assert.Equal("This payment does not need collecting.", Assert.Single(result.Errors).Value);
        Assert.Equal(expected, result.Plan.Payments[1].Status);
        Assert.Empty(context.Charges.Scheduled);
        Assert.Empty(context.Charges.Canceled);
    }

    [Fact]
    public async Task AnEarlyChargeThatFailsDaysLater_IsToldToTheCustomer()
    {
        // Arrange: charged early by staff, and processed by the bank for days.
        var context = new TestContextBuilder();
        var service = context.Build();
        var plan = await CreateActivePlanAsync(context, service);
        var payment = plan.Payments[1];
        var transaction = await context.Transactions.FindByIdAsync(payment.TransactionId, TestContext.Current.CancellationToken);

        // Act
        await new InstallmentPlanAutoChargeHandler(service).AutoChargeDeclinedAsync(transaction, "Insufficient funds.", payment.DueUtc, TestContext.Current.CancellationToken);

        // Assert: still scheduled for its due date, and the customer knows it didn't go through.
        Assert.Equal((InstallmentPaymentStatus.Scheduled, 0), (payment.Status, payment.ChargeAttempts));
        context.Notifications.Verify(
            notifications => notifications.SendAsync(It.IsAny<object>(), It.Is<INotificationMessage>(message => message.Subject == "We could not take your payment" && message.TextBody.Contains("Insufficient funds.", StringComparison.Ordinal)), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task AnEarlyChargeThatFailsDaysLater_NamesTheDueDateThePlanShows_WestOfUtc()
    {
        // Arrange: a due date is a day, kept as midnight, which is the evening before in Denver.
        var context = new TestContextBuilder();
        context.LocalClock = new FixedOffsetLocalClock(() => context.Clock.UtcNow, TimeSpan.FromHours(-7));
        var service = context.Build();
        var plan = await CreateActivePlanAsync(context, service);
        var payment = plan.Payments[1];
        payment.DueUtc = payment.DueUtc.Date;
        var transaction = await context.Transactions.FindByIdAsync(payment.TransactionId, TestContext.Current.CancellationToken);

        // Act
        await new InstallmentPlanAutoChargeHandler(service).AutoChargeDeclinedAsync(transaction, "Insufficient funds.", payment.DueUtc, TestContext.Current.CancellationToken);

        // Assert: the notice and the plan's history name the day the plan's page shows.
        var due = $" on {payment.DueUtc:d}.";
        context.Notifications.Verify(
            notifications => notifications.SendAsync(It.IsAny<object>(), It.Is<INotificationMessage>(message => message.TextBody.Contains(due, StringComparison.Ordinal)), It.IsAny<CancellationToken>()),
            Times.Once);
        Assert.Contains(due, plan.Events[^1].Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ChargeAsync_ForAPaymentHandedToTheCustomer_ChargesItOnceWithoutRetries()
    {
        // Arrange: the payment's charges ran out and it was handed to the customer.
        var context = new TestContextBuilder { Settings = new InstallmentPlanSettings { RetryDays = [] } };
        var service = context.Build();
        var plan = await CreateActivePlanAsync(context, service);
        var payment = plan.Payments[1];
        var transaction = await context.Transactions.FindByIdAsync(payment.TransactionId, TestContext.Current.CancellationToken);

        context.Clock.UtcNow = payment.DueUtc.AddHours(1);
        await context.DeclineAsync(transaction, "Declined.");

        int[] retryDays = null;

        context.Charges.OnCharge = charged =>
        {
            retryDays = charged.AutoCharge?.RetryDays;

            return context.PayAsync(charged);
        };

        // Act
        var result = await service.ChargeAsync(plan.ItemId, payment.Number, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded);
        Assert.Equal([], retryDays);
        Assert.Equal(InstallmentPaymentStatus.Paid, payment.Status);
    }

    [Fact]
    public async Task CancelAsync_CancelsWhatIsNotYetReceivedAndKeepsWhatIs()
    {
        // Arrange
        var context = new TestContextBuilder();
        var service = context.Build();
        var plan = await CreateActivePlanAsync(context, service);

        // Act
        var result = await service.CancelAsync(plan.ItemId, "Customer request", TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded);
        Assert.Equal(InstallmentPlanStatus.Canceled, plan.Status);
        Assert.Equal(InstallmentPaymentStatus.Paid, plan.DownPayment.Status);
        Assert.All(plan.Payments.Where(payment => payment.Number > 0), payment => Assert.Equal(InstallmentPaymentStatus.Canceled, payment.Status));
        Assert.All(
            context.Transactions.Transactions.Where(transaction => transaction.ObligationId != "0"),
            transaction => Assert.Equal(TransactionStatus.Canceled, transaction.Status));
        Assert.Equal(TransactionStatus.Paid, context.Transactions.Transactions.Single(transaction => transaction.ObligationId == "0").Status);

        // A canceled plan is never charged again.
        context.Clock.UtcNow = plan.Payments[1].DueUtc.AddDays(1);
        await service.ProcessAsync(plan.ItemId, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Single(context.Engine.Begun);
    }

    [Fact]
    public async Task CancelAsync_WhileThePayersOwnPaymentIsOnItsWay_IsRefusedBeforeAnythingChanges()
    {
        // Arrange: the customer paid the next one by its link, so the schedule knows nothing of it.
        var context = new TestContextBuilder();
        var service = context.Build();
        var plan = await CreateActivePlanAsync(context, service);
        context.InFlight.Add(plan.Payments[2].TransactionId);
        var before = plan.Payments.Select(payment => payment.Status).ToArray();

        // Act
        var canceled = await service.CancelAsync(plan.ItemId, "Changed their mind", TestContext.Current.CancellationToken);

        // Assert
        Assert.False(canceled.Succeeded);
        Assert.Equal(InstallmentPlanStatus.Active, plan.Status);
        Assert.Equal(before, plan.Payments.Select(payment => payment.Status));

        // Act and assert: once it ended, the plan can be canceled.
        context.InFlight.Clear();
        Assert.True((await service.CancelAsync(plan.ItemId, "Changed their mind", TestContext.Current.CancellationToken)).Succeeded);
    }

    [Fact]
    public async Task CancelAsync_ForAPlanThatStarted_TellsTheCustomer()
    {
        // Arrange
        var context = new TestContextBuilder();
        var service = context.Build();
        var plan = await CreateActivePlanAsync(context, service);

        // Act
        await service.CancelAsync(plan.ItemId, "Customer asked to stop.", TestContext.Current.CancellationToken);

        // Assert
        context.Notifications.Verify(
            notifications => notifications.SendAsync(It.IsAny<object>(), It.Is<INotificationMessage>(message => message.Subject.Contains("canceled", StringComparison.OrdinalIgnoreCase)), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task CancelAsync_ForADraft_TellsTheCustomerNothing()
    {
        // Arrange
        var context = new TestContextBuilder();
        var service = context.Build();
        var created = await service.CreateAsync(CreateRequest(), TestContext.Current.CancellationToken);

        // Act
        await service.CancelAsync(created.Plan.ItemId, null, TestContext.Current.CancellationToken);

        // Assert
        context.Notifications.Verify(
            notifications => notifications.SendAsync(It.IsAny<object>(), It.IsAny<INotificationMessage>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task CancelAsync_ForADraft_ClosesTheDownPaymentCheckout()
    {
        // Arrange
        var context = new TestContextBuilder();
        var service = context.Build();
        var plan = (await service.CreateAsync(CreateRequest(), TestContext.Current.CancellationToken)).Plan;

        // Act
        await service.CancelAsync(plan.ItemId, null, TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains(plan.DownPaymentSessionId, context.Engine.Canceled);
        Assert.Equal(TransactionStatus.Canceled, context.Transactions.Transactions.Single().Status);
    }

    [Fact]
    public async Task PaymentHandler_ProcessesOnlyThePlansOwnTransactions()
    {
        // Arrange
        var planService = new Mock<IInstallmentPlanService>();
        var handler = new InstallmentPlanTransactionPaymentHandler(planService.Object);

        // Act
        await handler.PaymentRecordedAsync(
            new TransactionPaymentRecordedContext(
                new Transaction { ReferenceType = SubscriptionConstants.InstallmentPlans.ReferenceType, ReferenceId = "plan-1" },
                new TransactionEvent()),
            TestContext.Current.CancellationToken);

        await handler.PaymentRecordedAsync(
            new TransactionPaymentRecordedContext(
                new Transaction { ReferenceType = "SubscriptionPlan", ReferenceId = "plan-2" },
                new TransactionEvent()),
            TestContext.Current.CancellationToken);

        // Assert
        planService.Verify(service => service.ProcessAsync("plan-1", false, It.IsAny<CancellationToken>()), Times.Once);
        planService.Verify(service => service.ProcessAsync("plan-2", It.IsAny<bool>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CreateAsync_WithAReference_CopiesItOntoThePlanAndEveryPayment()
    {
        // Arrange
        var context = new TestContextBuilder();
        var service = context.Build();
        var request = CreateRequest();
        request.ReferenceType = "Registration";
        request.ReferenceId = "reg-1";
        request.Properties = new Dictionary<string, object>
        {
            ["season"] = "2027",
        };

        // Act
        var plan = await CreateActiveAsync(context, service, request);

        // Assert
        Assert.Equal("Registration", plan.ReferenceType);
        Assert.Equal("reg-1", plan.ReferenceId);
        Assert.Equal("2027", plan.Properties["season"]);

        Assert.Equal(7, context.Transactions.Transactions.Count);
        Assert.All(context.Transactions.Transactions, transaction =>
        {
            Assert.Equal("Registration", transaction.ParentReferenceType);
            Assert.Equal("reg-1", transaction.ParentReferenceId);
            Assert.Equal("2027", transaction.Properties["season"]);
        });
    }

    [Fact]
    public async Task GetByParentReference_FromAnyPlanPayment_FindsTheRecordAndThePlan()
    {
        // Arrange
        var context = new TestContextBuilder();
        var service = context.Build();
        var request = CreateRequest();
        request.ReferenceType = "Registration";
        request.ReferenceId = "reg-1";

        var plan = await CreateActiveAsync(context, service, request);

        // Act
        var payments = await context.Transactions.GetByParentReferenceAsync("Registration", "reg-1", TestContext.Current.CancellationToken);
        var lastPayment = payments.Single(transaction => transaction.ObligationId == "6");
        var plans = await context.Plans.GetByReferenceAsync(lastPayment.ParentReferenceType, lastPayment.ParentReferenceId, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(7, payments.Count);
        Assert.Same(plan, Assert.Single(plans));
        Assert.Empty(await context.Transactions.GetByParentReferenceAsync("Registration", "reg-2", TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("Registration", null)]
    [InlineData(null, "reg-1")]
    public async Task CreateAsync_WithHalfAReference_IsRefused(string referenceType, string referenceId)
    {
        // Arrange
        var context = new TestContextBuilder();
        var request = CreateRequest();
        request.ReferenceType = referenceType;
        request.ReferenceId = referenceId;

        // Act
        var result = await context.Build().CreateAsync(request, TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains(result.Errors, error => error.Key == nameof(CreateInstallmentPlanRequest.ReferenceType));
        Assert.Empty(context.Transactions.Transactions);
    }

    [Fact]
    public async Task CreateAsync_WithoutADownPayment_TakesTheFirstPaymentNowAndSchedulesTheRestAfterIt()
    {
        // Arrange
        var context = new TestContextBuilder();
        var service = context.Build();
        var request = CreateRequest();
        request.DownPaymentAmount = 0m;
        request.FirstDueUtc = default;

        // Act
        var result = await service.CreateAsync(request, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded, string.Join(" ", result.Errors.Select(error => error.Value)));

        var plan = result.Plan;

        Assert.Null(plan.DownPayment);
        Assert.Equal(6, plan.Payments.Count);
        Assert.Equal(1200m, plan.Payments.Sum(payment => payment.Amount));
        Assert.Equal(1, plan.FirstPayment.Number);
        Assert.Equal(200m, plan.FirstPayment.Amount);
        Assert.Equal(_now, plan.FirstPayment.DueUtc);
        Assert.Equal(InstallmentPaymentStatus.Due, plan.FirstPayment.Status);

        var firstTransaction = Assert.Single(context.Transactions.Transactions);

        Assert.Equal(plan.FirstPayment.TransactionId, firstTransaction.ItemId);
        Assert.Equal(TransactionStatus.Outstanding, firstTransaction.Status);
        Assert.Equal(200m, firstTransaction.TotalAmount);
        Assert.Equal(firstTransaction.ItemId, Assert.Single(context.Engine.Started).ReferenceId);

        // Once the first payment is in, the card is kept and the remaining payments are scheduled a month apart.
        await context.Engine.BeginPaymentAsync(plan.DownPaymentSessionId, new BeginPaymentOptions { ProviderKey = ProviderKey }, TestContext.Current.CancellationToken);
        await context.Engine.TryCompleteAsync(plan.DownPaymentSessionId, TestContext.Current.CancellationToken);
        await service.ActivateAsync(plan.ItemId, TestContext.Current.CancellationToken);

        Assert.Equal(InstallmentPlanStatus.Active, plan.Status);
        Assert.Equal("pm_saved", plan.PaymentMethod.PaymentMethodReference);
        Assert.Equal(InstallmentPaymentStatus.Paid, plan.FirstPayment.Status);
        Assert.Equal(6, context.Transactions.Transactions.Count);
        Assert.Equal(_now.AddMonths(1), plan.Payments.Single(payment => payment.Number == 2).DueUtc);
        Assert.All(plan.Payments.Where(payment => payment.Number > 1), payment => Assert.Equal(InstallmentPaymentStatus.Scheduled, payment.Status));
    }

    [Fact]
    public async Task CreateAsync_WithoutADownPayment_RefusesAFirstPaymentDueLater()
    {
        // Arrange
        var context = new TestContextBuilder();
        var request = CreateRequest();
        request.DownPaymentAmount = 0m;

        // Act
        var result = await context.Build().CreateAsync(request, TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains(result.Errors, error => error.Key == nameof(CreateInstallmentPlanRequest.FirstDueUtc));
        Assert.Empty(context.Engine.Started);
    }

    [Fact]
    public async Task CreateFromTransactionAsync_MovesTheCustomersCheckoutOntoTheFirstPaymentAndKeepsTheBalanceOwed()
    {
        // Arrange
        var context = new TestContextBuilder();
        var service = context.Build();
        var transaction = await SeedSeasonFeeAsync(context);
        var checkout = SeedSettlementCheckout(context, transaction);

        // Act
        var result = await service.CreateFromTransactionAsync(ConvertRequest(transaction, checkout), TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded, string.Join(" ", result.Errors.Select(error => error.Value)));

        var plan = result.Plan;

        Assert.Equal(InstallmentPlanStatus.Draft, plan.Status);
        Assert.Equal(CustomerId, plan.OwnerId);
        Assert.Equal(transaction.ItemId, plan.SourceTransactionId);
        Assert.Equal("Registration", plan.ReferenceType);
        Assert.Equal("reg-1", plan.ReferenceId);
        Assert.Equal("2027", plan.Properties["season"]);
        Assert.Equal(InstallmentCollectionMethod.AutoCharge, plan.CollectionMethod);
        Assert.Equal(0m, plan.DownPaymentAmount);
        Assert.Equal(new[] { 100m, 100m, 100m }, plan.Payments.Select(payment => payment.Amount));
        Assert.Equal(checkout.SessionId, plan.DownPaymentSessionId);

        // The customer's own checkout takes the first payment; no other checkout is started.
        Assert.Empty(context.Engine.Started);

        var firstTransaction = await context.Transactions.FindByIdAsync(plan.FirstPayment.TransactionId, TestContext.Current.CancellationToken);

        Assert.Equal(TransactionStatus.Pending, firstTransaction.Status);
        Assert.Equal(100m, firstTransaction.TotalAmount);
        Assert.Equal("reg-1", firstTransaction.ParentReferenceId);
        Assert.Equal(firstTransaction.ItemId, checkout.ReferenceId);
        Assert.True(checkout.SavePaymentMethod);
        Assert.True(checkout.TryGet<CheckoutInvoice>(out var invoice));
        Assert.Equal(100m, invoice.DueNow);

        // Until the first payment is received, nothing changes for the balance.
        Assert.Equal(TransactionStatus.Outstanding, transaction.Status);
    }

    [Fact]
    public async Task CreateScheduleAsync_TakesAPaymentDueAtTheStartOfTodayInTheSitesZone_ButNotOneDaysAgo()
    {
        // Arrange: late in the evening in the site's zone it is already tomorrow in UTC, so the start of the site's
        // today is the day before in UTC.
        var context = new TestContextBuilder();
        var service = context.Build();
        var balance = new Transaction
        {
            ItemId = "tx-invoice",
            Title = "Invoice INV-1002",
            OwnerId = "invoice-2",
            OwnerKind = CustomerOwnerKind.Guest,
            ReferenceType = "Invoice",
            ReferenceId = "invoice-2",
            Currency = "USD",
            Amount = 200m,
            TotalAmount = 200m,
            Status = TransactionStatus.Outstanding,
            CreatedUtc = _now,
            UpdatedUtc = _now,
        };
        await context.Transactions.CreateAsync(balance, TestContext.Current.CancellationToken);

        // Act
        var daysAgo = await service.CreateScheduleAsync(new CreateInstallmentScheduleRequest
        {
            TransactionId = balance.ItemId,
            Payments = [new() { DueUtc = _now.AddDays(-2), Amount = 100m }, new() { DueUtc = _now.AddDays(30), Amount = 100m }],
        }, TestContext.Current.CancellationToken);
        var startOfToday = await service.CreateScheduleAsync(new CreateInstallmentScheduleRequest
        {
            TransactionId = balance.ItemId,
            Payments = [new() { DueUtc = _now.AddHours(-20), Amount = 100m }, new() { DueUtc = _now.AddDays(30), Amount = 100m }],
        }, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(daysAgo.Succeeded);
        Assert.True(startOfToday.Succeeded, string.Join(" ", startOfToday.Errors.Select(error => error.Value)));
    }

    [Fact]
    public async Task CreateScheduleAsync_SplitsAGuestsBalanceIntoDatedPayments_AndReplacesIt()
    {
        // Arrange: a $300 balance a guest owes for an account, split $100 in ten days and $200 in forty.
        var context = new TestContextBuilder();
        var service = context.Build();
        var balance = new Transaction
        {
            ItemId = "tx-invoice",
            Title = "Invoice INV-1001",
            OwnerId = "invoice-1",
            OwnerKind = CustomerOwnerKind.Guest,
            GuestContactName = "Acme Ltd.",
            GuestContactEmail = "ap@acme.example",
            ReferenceType = "Invoice",
            ReferenceId = "invoice-1",
            Currency = "USD",
            Amount = 300m,
            TotalAmount = 300m,
            Status = TransactionStatus.Outstanding,
            CreatedUtc = _now,
            UpdatedUtc = _now,
        };
        balance.SetPayer(new CrestApps.OrchardCore.Parties.Models.PartyRef("Account", "acme"));
        await context.Transactions.CreateAsync(balance, TestContext.Current.CancellationToken);

        // Act
        var wrongTotal = await service.CreateScheduleAsync(new CreateInstallmentScheduleRequest
        {
            TransactionId = balance.ItemId,
            Payments = [new() { DueUtc = _now.AddDays(10), Amount = 100m }, new() { DueUtc = _now.AddDays(40), Amount = 150m }],
        }, TestContext.Current.CancellationToken);
        var outOfOrder = await service.CreateScheduleAsync(new CreateInstallmentScheduleRequest
        {
            TransactionId = balance.ItemId,
            Payments = [new() { DueUtc = _now.AddDays(40), Amount = 100m }, new() { DueUtc = _now.AddDays(10), Amount = 200m }],
        }, TestContext.Current.CancellationToken);
        var created = await service.CreateScheduleAsync(new CreateInstallmentScheduleRequest
        {
            TransactionId = balance.ItemId,
            Payments = [new() { DueUtc = _now.AddDays(10), Amount = 100m }, new() { DueUtc = _now.AddDays(40), Amount = 200m }],
        }, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(wrongTotal.Succeeded);
        Assert.False(outOfOrder.Succeeded);
        Assert.True(created.Succeeded, string.Join(" ", created.Errors.Select(error => error.Value)));

        var plan = created.Plan;
        Assert.Equal((InstallmentPlanStatus.Active, InstallmentCollectionMethod.Invoice, "Invoice", "invoice-1"), (plan.Status, plan.CollectionMethod, plan.ReferenceType, plan.ReferenceId));
        Assert.Equal([(1, 100m), (2, 200m)], plan.Payments.Select(payment => (payment.Number, payment.Amount)));

        var second = await context.Transactions.FindByIdAsync(plan.Payments[1].TransactionId, TestContext.Current.CancellationToken);
        Assert.Equal((TransactionStatus.Outstanding, CustomerOwnerKind.Guest, "ap@acme.example", "Invoice", "invoice-1"), (second.Status, second.OwnerKind, second.GuestContactEmail, second.ParentReferenceType, second.ParentReferenceId));
        Assert.Equal("acme", second.GetPayer().Id);
        Assert.Equal(_now.AddDays(40), second.DueUtc);
        Assert.Equal(TransactionStatus.Canceled, (await context.Transactions.FindByIdAsync(balance.ItemId, TestContext.Current.CancellationToken)).Status);
    }

    [Fact]
    public async Task CreateScheduleAsync_ChargedAutomatically_ForAnAccount_ChargesTheAccountsPaymentMethod_AndTellsItWhenDeclined()
    {
        // Arrange: an invoice billed to an account, which keeps a card; the invoice itself owns the debt.
        var payLinks = new Mock<ITransactionPayLinkService>();
        payLinks
            .Setup(links => links.CreatePayUrlAsync(It.IsAny<Transaction>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Transaction transaction, CancellationToken _) => "https://site.example/pay/" + transaction.ItemId);
        var context = new TestContextBuilder { PayLinks = payLinks.Object };
        KeepDefault(context, _acme, "acme-card", "1881");
        var service = context.Build();
        var balance = await SeedAccountBalanceAsync(context);

        // Act
        var created = await service.CreateScheduleAsync(ScheduleRequest(balance), TestContext.Current.CancellationToken);

        // Assert: each payment is charged on its day, for the account, to whichever payment method is its default then.
        Assert.True(created.Succeeded, string.Join(" ", created.Errors.Select(error => error.Value)));
        Assert.Equal(InstallmentCollectionMethod.AutoCharge, created.Plan.CollectionMethod);

        foreach (var payment in created.Plan.Payments)
        {
            var transaction = await context.Transactions.FindByIdAsync(payment.TransactionId, TestContext.Current.CancellationToken);

            Assert.Equal((TransactionStatus.Pending, _acme), (transaction.Status, transaction.GetPayer()));
            Assert.Equal((payment.DueUtc, null, null), (transaction.AutoCharge.NextAttemptUtc, transaction.AutoCharge.SavedPaymentMethodId, transaction.AutoCharge.SourceSessionId));
            Assert.Contains("1881", transaction.AutoCollection.PaymentMethodDescription, StringComparison.Ordinal);
        }

        // Act: another payment method becomes the default, and the first payment is declined for good.
        KeepDefault(context, _acme, "acme-new-card", "5454");
        context.Clock.UtcNow = created.Plan.Payments[0].DueUtc;
        await service.ProcessAsync(created.Plan.ItemId, cancellationToken: TestContext.Current.CancellationToken);
        var first = await context.Transactions.FindByIdAsync(created.Plan.Payments[0].TransactionId, TestContext.Current.CancellationToken);
        first.AutoCharge.RetryDays = [];
        await context.DeclineAsync(first, "The card was declined.");

        // Assert: the account is told at the invoice's contact, about the card that was charged.
        Assert.Contains("5454", created.Plan.PaymentMethod.Describe(), StringComparison.Ordinal);
        Assert.Equal(TransactionStatus.Outstanding, first.Status);
        var told = Assert.Single(context.GuestMails);
        Assert.Equal("ap@acme.example", told.To);
        Assert.Contains("5454", told.TextBody, StringComparison.Ordinal);

        // They have no account to sign in to, so the notice carries the link that pays it.
        Assert.Contains("https://site.example/pay/" + first.ItemId, told.TextBody, StringComparison.Ordinal);
        Assert.DoesNotContain("sign in and pay", told.TextBody, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task CreateScheduleAsync_ChargedAutomatically_ForAnAccountWithoutOne_NeverUsesTheBuyersCard()
    {
        // Arrange: the buyer who placed it keeps a card of their own; the account that owes it keeps none.
        var context = new TestContextBuilder();
        KeepDefault(context, new PartyRef(PartyKinds.User, CustomerId), "buyers-own-card", "4242");
        var service = context.Build();
        var balance = await SeedAccountBalanceAsync(context, transaction =>
        {
            transaction.OwnerId = CustomerId;
            transaction.OwnerKind = CustomerOwnerKind.Authenticated;
        });

        // Act
        var created = await service.CreateScheduleAsync(ScheduleRequest(balance), TestContext.Current.CancellationToken);

        // Assert
        Assert.False(created.Succeeded);
        Assert.Equal(nameof(CreateInstallmentScheduleRequest.CollectionMethod), Assert.Single(created.Errors).Key);
        Assert.Equal(TransactionStatus.Outstanding, balance.Status);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ADeclinedChargeOfAnAccountsCard_TellsTheBuyerWithoutTheCard_AndAsksTheAccountsBillingContactsToPay(bool hasContacts)
    {
        // Arrange: a user ordered for an account, whose payment method is charged.
        var sent = new List<(string UserId, INotificationMessage Message)>();
        var context = new TestContextBuilder { BillingUserIds = hasContacts ? ["admin-1"] : [] };
        context.Notifications
            .Setup(notifications => notifications.SendAsync(It.IsAny<object>(), It.IsAny<INotificationMessage>(), It.IsAny<CancellationToken>()))
            .Callback((object user, INotificationMessage message, CancellationToken _) => sent.Add((((User)user).UserId, message)))
            .ReturnsAsync(new NotificationSendResult { SuccessfulCount = 1 });
        KeepDefault(context, _acme, "acme-card", "1881");
        var service = context.Build();
        var balance = await SeedAccountBalanceAsync(context, transaction =>
        {
            transaction.OwnerId = CustomerId;
            transaction.OwnerKind = CustomerOwnerKind.Authenticated;
        });
        var plan = (await service.CreateScheduleAsync(ScheduleRequest(balance), TestContext.Current.CancellationToken)).Plan;
        var first = await context.Transactions.FindByIdAsync(plan.Payments[0].TransactionId, TestContext.Current.CancellationToken);
        context.Clock.UtcNow = plan.Payments[0].DueUtc;
        first.AutoCharge.RetryDays = [1];

        // Act: declined with a retry, then for good.
        await context.DeclineAsync(first, "Declined.");
        await context.DeclineAsync(first, "Declined.");

        // Assert
        Assert.Equal(hasContacts ? [CustomerId, "admin-1", "admin-1"] : [CustomerId, CustomerId], sent.Select(item => item.UserId));
        Assert.DoesNotContain(sent, item => item.UserId == CustomerId && item.Message.TextBody.Contains("1881", StringComparison.Ordinal));
        Assert.All(sent.SkipLast(1), item => Assert.Contains("try again", item.Message.TextBody, StringComparison.Ordinal));
        Assert.All(sent.Where(item => item.UserId == "admin-1"), item => Assert.Contains("1881", item.Message.TextBody, StringComparison.Ordinal));
        Assert.Contains("sign in and pay", sent[^1].Message.TextBody, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ADeclinedChargeOfAnAccount_WithNobodyToTell_IsReportedToStaffOnce()
    {
        // Arrange: the account has no billing contact, and its debt has no buyer to reach.
        var context = new TestContextBuilder();
        KeepDefault(context, _acme, "acme-card", "1881");
        var service = context.Build();
        var balance = await SeedAccountBalanceAsync(context, transaction =>
        {
            transaction.GuestContactEmail = null;
            transaction.PayerContact = null;
        });
        var plan = (await service.CreateScheduleAsync(ScheduleRequest(balance), TestContext.Current.CancellationToken)).Plan;
        var first = await context.Transactions.FindByIdAsync(plan.Payments[0].TransactionId, TestContext.Current.CancellationToken);
        context.Clock.UtcNow = plan.Payments[0].DueUtc;
        first.AutoCharge.RetryDays = [1];

        // Act: declined with a retry, then for good.
        await context.DeclineAsync(first, "Declined.");
        await context.DeclineAsync(first, "Declined.");

        // Assert
        var issue = Assert.Single(context.Issues.Recorded);
        Assert.Equal((PaymentIssueKinds.PayerNotTold, first.ItemId), (issue.Kind, issue.ReferenceId));
        Assert.Empty(context.GuestMails);
    }

    [Fact]
    public async Task ADeclineWithNoPaymentMethodLeft_NamesNone()
    {
        // Arrange: the account removed its only payment method after the plan was made.
        var context = new TestContextBuilder();
        KeepDefault(context, _acme, "acme-card", "1881");
        var service = context.Build();
        var balance = await SeedAccountBalanceAsync(context);
        var plan = (await service.CreateScheduleAsync(ScheduleRequest(balance), TestContext.Current.CancellationToken)).Plan;
        var first = await context.Transactions.FindByIdAsync(plan.Payments[0].TransactionId, TestContext.Current.CancellationToken);
        context.SavedCards.Setup(store => store.GetDefaultAsync(_acme, It.IsAny<CancellationToken>())).ReturnsAsync((CustomerPaymentMethod)null);
        context.Clock.UtcNow = plan.Payments[0].DueUtc;
        first.AutoCharge.RetryDays = [];

        // Act
        await context.DeclineAsync(first, "No payment method is on file.");

        // Assert
        Assert.DoesNotContain("1881", Assert.Single(context.GuestMails).TextBody, StringComparison.Ordinal);
    }

    private static readonly PartyRef _acme = new(PartyKinds.Account, "acme");

    private static void KeepDefault(TestContextBuilder context, PartyRef owner, string id, string last4)
        => context.SavedCards
            .Setup(store => store.GetDefaultAsync(owner, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CustomerPaymentMethod
            {
                ItemId = id,
                Owner = owner,
                IsDefault = true,
                PaymentMethod = new SavedPaymentMethod { ProviderKey = ProviderKey, CustomerReference = "cus_" + owner.Id, PaymentMethodReference = "pm_" + id, Brand = "visa", Last4 = last4 },
            });

    private static CreateInstallmentScheduleRequest ScheduleRequest(Transaction balance)
        => new()
        {
            TransactionId = balance.ItemId,
            CollectionMethod = InstallmentCollectionMethod.AutoCharge,
            Payments = [new() { DueUtc = _now.AddDays(10), Amount = 100m }, new() { DueUtc = _now.AddDays(40), Amount = 200m }],
        };

    private static async Task<Transaction> SeedAccountBalanceAsync(TestContextBuilder context, Action<Transaction> configure = null)
    {
        var balance = new Transaction
        {
            ItemId = "tx-invoice",
            Title = "Invoice INV-1001",
            OwnerId = "invoice-1",
            OwnerKind = CustomerOwnerKind.Guest,
            GuestContactName = "Acme Ltd.",
            GuestContactEmail = "ap@acme.example",
            PayerContact = new ContactInfo { Name = "Acme Ltd.", Email = "ap@acme.example" },
            ReferenceType = "Invoice",
            ReferenceId = "invoice-1",
            Currency = "USD",
            Amount = 300m,
            TotalAmount = 300m,
            Status = TransactionStatus.Outstanding,
            CreatedUtc = _now,
            UpdatedUtc = _now,
        };

        balance.SetPayer(_acme);
        configure?.Invoke(balance);
        await context.Transactions.CreateAsync(balance, TestContext.Current.CancellationToken);

        return balance;
    }

    [Fact]
    public async Task CreateFromTransactionAsync_AfterTheFirstPayment_KeepsTheCardReplacesTheBalanceAndChargesTheRestAutomatically()
    {
        // Arrange
        var context = new TestContextBuilder();
        var service = context.Build();
        var transaction = await SeedSeasonFeeAsync(context);
        var checkout = SeedSettlementCheckout(context, transaction);
        var plan = (await service.CreateFromTransactionAsync(ConvertRequest(transaction, checkout), TestContext.Current.CancellationToken)).Plan;

        // Act
        await context.Engine.BeginPaymentAsync(checkout.SessionId, new BeginPaymentOptions { ProviderKey = ProviderKey }, TestContext.Current.CancellationToken);
        await context.Engine.TryCompleteAsync(checkout.SessionId, TestContext.Current.CancellationToken);
        await service.ProcessAsync(plan.ItemId, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(InstallmentPlanStatus.Active, plan.Status);
        Assert.Equal("pm_saved", plan.PaymentMethod.PaymentMethodReference);
        Assert.Equal(TransactionStatus.Canceled, transaction.Status);

        var payments = await context.Transactions.GetByParentReferenceAsync("Registration", "reg-1", TestContext.Current.CancellationToken);

        Assert.Equal(3, payments.Count);
        Assert.All(
            payments.Where(payment => payment.ItemId != plan.FirstPayment.TransactionId),
            payment => Assert.Equal("Visa •••• 4242", payment.AutoCollection?.PaymentMethodDescription));

        // Each later payment is charged on its due date to the card the customer's checkout kept, by the saved card
        // charge service.
        var charge = (await context.Transactions.FindByIdAsync(plan.Payments[1].TransactionId, TestContext.Current.CancellationToken)).AutoCharge;

        Assert.Equal((checkout.SessionId, plan.Payments[1].DueUtc), (charge.SourceSessionId, charge.NextAttemptUtc));
        Assert.Equal(InstallmentPaymentStatus.Scheduled, plan.Payments[1].Status);
    }

    [Fact]
    public async Task CreateFromTransactionAsync_WithADownPaymentOption_SchedulesTheFirstPaymentAPeriodLater()
    {
        // Arrange
        var context = new TestContextBuilder();
        var service = context.Build();
        var transaction = await SeedSeasonFeeAsync(context);
        var checkout = SeedSettlementCheckout(context, transaction);
        var request = ConvertRequest(transaction, checkout);
        request.Option.DownPaymentAmount = 60m;

        // Act
        var result = await service.CreateFromTransactionAsync(request, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded, string.Join(" ", result.Errors.Select(error => error.Value)));
        Assert.Equal(60m, result.Plan.DownPayment.Amount);
        Assert.Equal(new[] { 80m, 80m, 80m }, result.Plan.Payments.Where(payment => payment.Number > 0).Select(payment => payment.Amount));
        Assert.Equal(_now.Date.AddMonths(1), result.Plan.Payments.Single(payment => payment.Number == 1).DueUtc);

        Assert.True(checkout.TryGet<CheckoutInvoice>(out var invoice));
        Assert.Equal(60m, invoice.DueNow);
    }

    [Fact]
    public async Task CreateFromTransactionAsync_WhenTheCustomerLeavesTheCheckout_ClosesThePlanAndLeavesTheBalanceOwed()
    {
        // Arrange
        var context = new TestContextBuilder();
        var service = context.Build();
        var transaction = await SeedSeasonFeeAsync(context);
        var checkout = SeedSettlementCheckout(context, transaction);
        var plan = (await service.CreateFromTransactionAsync(ConvertRequest(transaction, checkout), TestContext.Current.CancellationToken)).Plan;

        await context.Engine.CancelAsync(checkout.SessionId, "Abandoned.", TestContext.Current.CancellationToken);

        // Act
        await service.ProcessAsync(plan.ItemId, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(InstallmentPlanStatus.Canceled, plan.Status);
        Assert.Equal(TransactionStatus.Outstanding, transaction.Status);

        var firstTransaction = await context.Transactions.FindByIdAsync(plan.FirstPayment.TransactionId, TestContext.Current.CancellationToken);

        Assert.Equal(TransactionStatus.Canceled, firstTransaction.Status);
    }

    [Fact]
    public async Task CreateFromTransactionAsync_WhenTheBalanceIsPaidAnotherWay_ClosesThePlanAndItsCheckout()
    {
        // Arrange
        var context = new TestContextBuilder();
        var service = context.Build();
        var transaction = await SeedSeasonFeeAsync(context);
        var checkout = SeedSettlementCheckout(context, transaction);
        var plan = (await service.CreateFromTransactionAsync(ConvertRequest(transaction, checkout), TestContext.Current.CancellationToken)).Plan;

        transaction.AmountPaid = transaction.TotalAmount;
        transaction.Status = TransactionStatus.Paid;

        // Act
        await service.ProcessAsync(plan.ItemId, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(InstallmentPlanStatus.Canceled, plan.Status);
        Assert.Contains(checkout.SessionId, context.Engine.Canceled);
    }

    /// <summary>
    /// The balance was settled another way, and the first payment arrives, or is on its way, while the plan's checkout is
    /// closed. The plan isn't closed over it: it starts or closes once the payment is known.
    /// </summary>
    [Theory]
    [InlineData(CheckoutCompletionStatus.AlreadyCompleted)]
    [InlineData(CheckoutCompletionStatus.Pending)]
    public async Task CreateFromTransactionAsync_WhenTheFirstPaymentArrivesAsTheCheckoutIsClosed_KeepsThePlan(CheckoutCompletionStatus answer)
    {
        // Arrange
        var context = new TestContextBuilder();
        var service = context.Build();
        var transaction = await SeedSeasonFeeAsync(context);
        var checkout = SeedSettlementCheckout(context, transaction);
        var plan = (await service.CreateFromTransactionAsync(ConvertRequest(transaction, checkout), TestContext.Current.CancellationToken)).Plan;

        transaction.AmountPaid = transaction.TotalAmount;
        transaction.Status = TransactionStatus.Paid;
        context.Engine.CancelAnswer = answer;

        // Act
        await service.ProcessAsync(plan.ItemId, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        // Canceled only when nothing was paid: a payment that was taken stays with its plan.
        Assert.Equal([checkout.SessionId], context.Engine.CanceledUnlessPaid);
        Assert.Equal(InstallmentPlanStatus.Draft, plan.Status);
        Assert.All(plan.Payments, payment => Assert.NotEqual(InstallmentPaymentStatus.Canceled, payment.Status));
    }

    [Fact]
    public async Task CreateFromTransactionAsync_ForABalanceAlreadyPaidInInstallments_IsRefused()
    {
        // Arrange
        var context = new TestContextBuilder();
        var service = context.Build();
        var transaction = await SeedSeasonFeeAsync(context);
        var checkout = SeedSettlementCheckout(context, transaction);
        var plan = (await service.CreateFromTransactionAsync(ConvertRequest(transaction, checkout), TestContext.Current.CancellationToken)).Plan;

        plan.Status = InstallmentPlanStatus.Active;

        var secondCheckout = SeedSettlementCheckout(context, transaction, "session-second");

        // Act
        var result = await service.CreateFromTransactionAsync(ConvertRequest(transaction, secondCheckout), TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.Succeeded);
        Assert.Contains(result.Errors, error => error.Key == nameof(CreateInstallmentPlanFromTransactionRequest.TransactionId));
        Assert.Equal(transaction.ItemId, secondCheckout.ReferenceId);
    }

    [Fact]
    public async Task CreateFromTransactionAsync_AgainAfterALeftCheckout_ClosesTheEarlierPlan()
    {
        // Arrange
        var context = new TestContextBuilder();
        var service = context.Build();
        var transaction = await SeedSeasonFeeAsync(context);
        var firstCheckout = SeedSettlementCheckout(context, transaction);
        var abandoned = (await service.CreateFromTransactionAsync(ConvertRequest(transaction, firstCheckout), TestContext.Current.CancellationToken)).Plan;
        var secondCheckout = SeedSettlementCheckout(context, transaction, "session-second");

        // Act
        var result = await service.CreateFromTransactionAsync(ConvertRequest(transaction, secondCheckout), TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded, string.Join(" ", result.Errors.Select(error => error.Value)));
        Assert.Equal(InstallmentPlanStatus.Canceled, abandoned.Status);
        Assert.Contains(firstCheckout.SessionId, context.Engine.Canceled);
        Assert.Equal(InstallmentPlanStatus.Draft, result.Plan.Status);
    }

    [Theory]
    [InlineData("guest")]
    [InlineData("partly-paid")]
    [InlineData("plan-payment")]
    [InlineData("recurring")]
    [InlineData("account-owes")]
    public async Task CreateFromTransactionAsync_ForABalanceThatCannotBeSplit_IsRefused(string kind)
    {
        // Arrange
        var context = new TestContextBuilder();
        var service = context.Build();
        var transaction = await SeedSeasonFeeAsync(context);

        switch (kind)
        {
            case "guest":
                transaction.OwnerKind = CustomerOwnerKind.Guest;
                break;
            case "partly-paid":
                transaction.AmountPaid = 50m;
                break;
            case "plan-payment":
                transaction.ReferenceType = SubscriptionConstants.InstallmentPlans.ReferenceType;
                break;
            case "recurring":
                transaction.Recurrence = new TransactionRecurrence();
                break;
            case "account-owes":
                transaction.SetPayer(_acme);
                break;
        }

        var checkout = SeedSettlementCheckout(context, transaction);

        // Act
        var result = await service.CreateFromTransactionAsync(ConvertRequest(transaction, checkout), TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.Succeeded);
        Assert.Empty(context.Plans.Plans);
        Assert.Equal(transaction.ItemId, checkout.ReferenceId);
        Assert.False(checkout.SavePaymentMethod);
    }

    [Fact]
    public async Task CreateFromTransactionAsync_EveryPayment_IsOwedByWhoeverOwedTheBalance()
    {
        // Arrange: a customer record owes it, and the buyer who placed it is the user that record belongs to.
        var customer = new PartyRef(PartyKinds.Customer, "customer-record-1");
        var context = new TestContextBuilder
        {
            PaymentMethodOwners = Mock.Of<IPaymentMethodOwnerResolver>(resolver =>
                resolver.GetOwnersAsync(customer, It.IsAny<CancellationToken>()) == Task.FromResult<IReadOnlyList<PartyRef>>(new[] { customer, new PartyRef(PartyKinds.User, CustomerId) })),
        };
        var service = context.Build();
        var transaction = await SeedSeasonFeeAsync(context);
        transaction.SetPayer(customer);
        var checkout = SeedSettlementCheckout(context, transaction);

        // Act
        var created = await service.CreateFromTransactionAsync(ConvertRequest(transaction, checkout), TestContext.Current.CancellationToken);
        Assert.True(created.Succeeded, string.Join(" ", created.Errors.Select(error => error.Value)));
        await context.Engine.BeginPaymentAsync(checkout.SessionId, new BeginPaymentOptions { ProviderKey = ProviderKey }, TestContext.Current.CancellationToken);
        await context.Engine.TryCompleteAsync(checkout.SessionId, TestContext.Current.CancellationToken);
        await service.ProcessAsync(created.Plan.ItemId, cancellationToken: TestContext.Current.CancellationToken);

        // Assert: the payment taken now and the later ones are the customer record's, not the buyer's.
        Assert.Equal(InstallmentPlanStatus.Active, created.Plan.Status);
        Assert.Equal(3, created.Plan.Payments.Count);

        foreach (var payment in created.Plan.Payments)
        {
            Assert.Equal(customer, (await context.Transactions.FindByIdAsync(payment.TransactionId, TestContext.Current.CancellationToken)).GetPayer());
        }
    }

    [Fact]
    public async Task CreateFromTransactionAsync_AfterAPaymentWasBegun_IsRefused()
    {
        // Arrange
        var context = new TestContextBuilder();
        var service = context.Build();
        var transaction = await SeedSeasonFeeAsync(context);
        var checkout = SeedSettlementCheckout(context, transaction);

        await context.Attempts.CreateAsync(new PaymentAttempt
        {
            ItemId = "attempt-begun",
            SessionId = checkout.SessionId,
            ProviderKey = ProviderKey,
            State = PaymentAttemptState.Pending,
        }, TestContext.Current.CancellationToken);

        // Act
        var result = await service.CreateFromTransactionAsync(ConvertRequest(transaction, checkout), TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains(result.Errors, error => error.Key == nameof(CreateInstallmentPlanFromTransactionRequest.CheckoutSessionId));
        Assert.Empty(context.Plans.Plans);
    }

    private static async Task<InstallmentPlan> CreateActiveAsync(TestContextBuilder context, DefaultInstallmentPlanService service, CreateInstallmentPlanRequest request)
    {
        var result = await service.CreateAsync(request, TestContext.Current.CancellationToken);

        Assert.True(result.Succeeded, string.Join(" ", result.Errors.Select(error => error.Value)));

        await context.Engine.BeginPaymentAsync(result.Plan.DownPaymentSessionId, new BeginPaymentOptions { ProviderKey = ProviderKey }, TestContext.Current.CancellationToken);
        await context.Engine.TryCompleteAsync(result.Plan.DownPaymentSessionId, TestContext.Current.CancellationToken);
        await service.ActivateAsync(result.Plan.ItemId, TestContext.Current.CancellationToken);

        Assert.Equal(InstallmentPlanStatus.Active, result.Plan.Status);

        return result.Plan;
    }

    /// <summary>
    /// Round 5: an order paid later whose balance the customer chose to pay in installments was never released, because
    /// the plan's payments name the plan rather than the order and the balance itself was canceled when the plan replaced
    /// it. What the order held back (downloads, memberships) was never delivered. The plan's completion now releases it,
    /// once.
    /// </summary>
    [Fact]
    public async Task AnOrdersBalancePaidInInstallments_ReleasesTheOrderOnce_WhenThePlanIsPaidInFull()
    {
        // Arrange
        var context = new TestContextBuilder();
        var (order, released, orderHandler) = CreateOrderSettlement(context, context.Transactions);

        context.PlanEvents.Add(orderHandler);
        context.MoreTransactionEvents.Add(orderHandler);

        var service = context.Build();
        var balance = await SeedOrderBalanceAsync(context.Transactions, "tx-order", order.ItemId);
        var checkout = SeedSettlementCheckout(context, balance);
        var plan = (await service.CreateFromTransactionAsync(ConvertRequest(balance, checkout), TestContext.Current.CancellationToken)).Plan;

        // The first payment, taken while the card is entered, starts the plan and cancels the balance it replaces; that
        // alone delivers nothing.
        await context.Engine.BeginPaymentAsync(checkout.SessionId, new BeginPaymentOptions { ProviderKey = ProviderKey }, TestContext.Current.CancellationToken);
        await context.Engine.TryCompleteAsync(checkout.SessionId, TestContext.Current.CancellationToken);
        await service.ProcessAsync(plan.ItemId, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(InstallmentPlanStatus.Active, plan.Status);
        Assert.Equal(TransactionStatus.Canceled, balance.Status);
        Assert.Null(order.PaymentSettledUtc);

        // Act: the rest is collected, and the plan is brought up to date again afterwards.
        foreach (var payment in plan.Payments.Where(payment => payment.Status != InstallmentPaymentStatus.Paid).ToList())
        {
            await context.PayAsync(await context.Transactions.FindByIdAsync(payment.TransactionId, TestContext.Current.CancellationToken));
        }

        await service.ProcessAsync(plan.ItemId, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(InstallmentPlanStatus.Completed, plan.Status);
        Assert.Equal(_now, order.PaymentSettledUtc);
        released.Verify(handler => handler.PaymentSettledAsync(It.IsAny<global::CrestApps.OrchardCore.Orders.Core.Services.OrderPaidContext>(), It.IsAny<CancellationToken>()), Times.Once());
    }

    /// <summary>
    /// Round 6 review: a plan that completes is saved complete and marked, with what completed it, before what it pays
    /// for is told; the telling runs in a unit of work of its own and clears the mark.
    /// </summary>
    [Fact]
    public async Task APlansCompletion_IsSavedMarkedFirst_AndTheMarkIsClearedOnceAnnounced()
    {
        // Arrange
        var context = new TestContextBuilder();
        InstallmentPlan plan = null;
        var marks = new List<bool>();

        context.Session.Setup(session => session.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .Callback(() => marks.Add(plan is { Status: InstallmentPlanStatus.Completed, CompletionAnnouncementPending: true }))
            .Returns(Task.CompletedTask);

        bool? markedWhenTold = null;
        var handler = new Mock<IInstallmentPlanEventHandler>();
        handler.Setup(value => value.CompletedAsync(It.IsAny<InstallmentPlanCompletedContext>(), It.IsAny<CancellationToken>()))
            .Callback(() => markedWhenTold = marks.Contains(true))
            .Returns(Task.CompletedTask);
        context.PlanEvents.Add(handler.Object);

        var service = context.Build();
        plan = await CreateActivePlanAsync(context, service, InstallmentCollectionMethod.Invoice);
        PayEveryTransaction(context);

        // Act
        await service.ProcessAsync(plan.ItemId, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.True(markedWhenTold);
        Assert.Equal(InstallmentPlanStatus.Completed, plan.Status);
        Assert.False(plan.CompletionAnnouncementPending);
        handler.Verify(value => value.CompletedAsync(It.IsAny<InstallmentPlanCompletedContext>(), It.IsAny<CancellationToken>()), Times.Once());
    }

    /// <summary>
    /// Round 6 review: a handler that failed made the plan service cancel the request's whole unit of work, so what
    /// completed the plan (a settlement, a card's charge) and every later write of the request were lost. With a real
    /// unit of work: the plan is saved complete and marked, and the caller's settlement in the same unit of work is
    /// committed when it saves; the next run makes nothing due or charged again.
    /// </summary>
    [Fact]
    public async Task AFailingAnnouncement_LeavesThePlanCompleteAndMarked_AndTheCallersSettlementCommitted()
    {
        await using var database = await PlanDatabase.CreateAsync();
        var context = new TestContextBuilder { SqlStore = database.Store };
        var handler = new SwitchableOrderRelease { Fails = true };

        context.PlanEvents.Add(handler);

        var service = context.Build();
        await SeedPaidOffPlanAsync(context, "plan-1", firstDueUtc: _now.AddDays(-30));

        // The caller's settlement of the last payment, in the same unit of work.
        await new TransactionStore(context.SqlSession, context.Clock).CreateAsync(new Transaction { ItemId = "tx-settlement", Title = "Settlement", Currency = "USD", Amount = 100m, TotalAmount = 100m, CreatedUtc = _now, UpdatedUtc = _now }, TestContext.Current.CancellationToken);

        // Act: the plan is brought up to date, and the request ends.
        var result = await service.ProcessAsync("plan-1", cancellationToken: TestContext.Current.CancellationToken);
        await context.SqlSession.SaveChangesAsync(TestContext.Current.CancellationToken);

        var scheduledBefore = context.Charges.Scheduled.Count;
        await service.ProcessAsync("plan-1", cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded);
        Assert.Equal(0, handler.Released);

        await using var reader = database.Store.CreateSession();
        var stored = await new InstallmentPlanStore(reader, context.Clock).FindByIdAsync("plan-1", TestContext.Current.CancellationToken);

        Assert.Equal((InstallmentPlanStatus.Completed, true), (stored.Status, stored.CompletionAnnouncementPending));
        Assert.NotNull(await new TransactionStore(reader, context.Clock).FindByIdAsync("tx-settlement", TestContext.Current.CancellationToken));
        Assert.Equal(scheduledBefore, context.Charges.Scheduled.Count);
        Assert.Empty(context.Charges.Charged);
    }

    [Fact]
    public async Task TheSweep_AnnouncesAPlanWhoseAnnouncementFailed_OnceTheHandlerRecovers()
    {
        await using var database = await PlanDatabase.CreateAsync();
        var context = new TestContextBuilder { SqlStore = database.Store };
        var handler = new SwitchableOrderRelease { Fails = true };

        context.PlanEvents.Add(handler);

        var service = context.Build();
        await SeedPaidOffPlanAsync(context, "plan-1", firstDueUtc: _now.AddDays(-30));

        await service.ProcessAsync("plan-1", cancellationToken: TestContext.Current.CancellationToken);
        await context.SqlSession.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act: the handler recovers; the sweep runs twice once the wait after the failure is over.
        handler.Fails = false;
        context.Clock.UtcNow = _now.Add(InstallmentPlanCompletionAnnouncer.FirstRetryDelay);
        await RunSweepAsync(context, service);
        await RunSweepAsync(context, service);

        // Assert: told once, and no longer marked.
        Assert.Equal(1, handler.Released);

        await using var reader = database.Store.CreateSession();
        var stored = await new InstallmentPlanStore(reader, context.Clock).FindByIdAsync("plan-1", TestContext.Current.CancellationToken);

        Assert.Equal((InstallmentPlanStatus.Completed, false), (stored.Status, stored.CompletionAnnouncementPending));
    }

    [Fact]
    public async Task OnePlansFailingAnnouncement_DoesNotStopTheNextPlanInTheSameSweepFromSaving()
    {
        await using var database = await PlanDatabase.CreateAsync();
        var context = new TestContextBuilder { SqlStore = database.Store };
        var handler = new SwitchableOrderRelease { FailsFor = "plan-a" };

        context.PlanEvents.Add(handler);

        var service = context.Build();

        // The sweep reaches plan-a first: its next payment falls due earlier.
        await SeedPaidOffPlanAsync(context, "plan-a", firstDueUtc: _now.AddDays(-60));
        await SeedPaidOffPlanAsync(context, "plan-b", firstDueUtc: _now.AddDays(-30));

        // Act
        await RunSweepAsync(context, service);

        // Assert
        await using var reader = database.Store.CreateSession();
        var plans = new InstallmentPlanStore(reader, context.Clock);
        var a = await plans.FindByIdAsync("plan-a", TestContext.Current.CancellationToken);
        var b = await plans.FindByIdAsync("plan-b", TestContext.Current.CancellationToken);

        Assert.Equal((InstallmentPlanStatus.Completed, true), (a.Status, a.CompletionAnnouncementPending));
        Assert.Equal((InstallmentPlanStatus.Completed, false), (b.Status, b.CompletionAnnouncementPending));
        Assert.Equal(1, handler.Released);
    }

    /// <summary>
    /// Round 6 final review: an announcement that kept failing re-ran the order's handlers on every sweep, repeating what
    /// they do outside a unit of work (workflows, e-mails, deferred tasks). Each failure is counted on the plan now, and
    /// the plan waits longer before each try.
    /// </summary>
    [Fact]
    public async Task AFailingAnnouncement_WaitsLongerBeforeEachTry()
    {
        await using var database = await PlanDatabase.CreateAsync();
        var context = new TestContextBuilder { SqlStore = database.Store };
        var handler = new SwitchableOrderRelease { Fails = true };

        context.PlanEvents.Add(handler);

        var service = context.Build();
        await SeedPaidOffPlanAsync(context, "plan-1", firstDueUtc: _now.AddDays(-30));

        // Act: completes and fails once; the sweeps before the first wait is over try nothing.
        await service.ProcessAsync("plan-1", cancellationToken: TestContext.Current.CancellationToken);
        await context.SqlSession.SaveChangesAsync(TestContext.Current.CancellationToken);
        await RunSweepAsync(context, service);
        context.Clock.UtcNow = _now.AddMinutes(14);
        await RunSweepAsync(context, service);

        var triesBeforeTheWait = handler.Tries;

        context.Clock.UtcNow = _now.AddMinutes(15);
        await RunSweepAsync(context, service);

        // Assert: tried again once the 15 minutes passed, then told to wait 30.
        var stored = await ReadPlanAsync(database, context, "plan-1");

        Assert.Equal((1, 2), (triesBeforeTheWait, handler.Tries));
        Assert.Equal((2, _now.AddMinutes(15 + 30)), (stored.CompletionAnnouncementAttempts, stored.NextCompletionAnnouncementUtc));
        Assert.True(stored.CompletionAnnouncementPending);
        Assert.Equal("The order could not be saved.", stored.CompletionAnnouncementError);
    }

    [Fact]
    public async Task AnAnnouncementThatKeepsFailing_StopsAfterItsLastTry_AndStaffAreToldOnce()
    {
        await using var database = await PlanDatabase.CreateAsync();
        var context = new TestContextBuilder { SqlStore = database.Store };
        var handler = new SwitchableOrderRelease { Fails = true };

        context.PlanEvents.Add(handler);

        var service = context.Build();
        await SeedPaidOffPlanAsync(context, "plan-1", firstDueUtc: _now.AddDays(-30));

        await service.ProcessAsync("plan-1", cancellationToken: TestContext.Current.CancellationToken);
        await context.SqlSession.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act: a sweep a day for longer than the plan is tried.
        for (var day = 1; day <= InstallmentPlanCompletionAnnouncer.MaximumAttempts + 3; day++)
        {
            context.Clock.UtcNow = _now.AddDays(day);
            await RunSweepAsync(context, service);
        }

        // Assert
        var stored = await ReadPlanAsync(database, context, "plan-1");
        var issue = Assert.Single(context.Issues.Recorded);

        Assert.Equal(InstallmentPlanCompletionAnnouncer.MaximumAttempts, handler.Tries);
        Assert.Equal((InstallmentPlanStatus.Completed, false, InstallmentPlanCompletionAnnouncer.MaximumAttempts), (stored.Status, stored.CompletionAnnouncementPending, stored.CompletionAnnouncementAttempts));
        Assert.Equal((PaymentIssueKinds.CompletionNotAnnounced, SubscriptionConstants.InstallmentPlans.ReferenceType, "plan-1"), (issue.Kind, issue.ReferenceType, issue.ReferenceId));
    }

    [Theory]
    [InlineData(1, InstallmentPlanCompletionAnnouncerDelays.FifteenMinutes)]
    [InlineData(2, InstallmentPlanCompletionAnnouncerDelays.ThirtyMinutes)]
    [InlineData(4, InstallmentPlanCompletionAnnouncerDelays.TwoHours)]
    [InlineData(7, InstallmentPlanCompletionAnnouncerDelays.SixteenHours)]
    [InlineData(8, InstallmentPlanCompletionAnnouncerDelays.OneDay)]
    [InlineData(30, InstallmentPlanCompletionAnnouncerDelays.OneDay)]
    public void TheWaitBeforeATry_DoublesUpToADay(int failures, int minutes)
        => Assert.Equal(TimeSpan.FromMinutes(minutes), InstallmentPlanCompletionAnnouncer.GetRetryDelay(failures));

    /// <summary>
    /// Round 6 final review: only the announcer's branch outside a shell was tested. In a shell (as the sweep and the
    /// checkout run), the handlers run in a child shell scope whose session Orchard Core commits when the scope ends and
    /// cancels when it fails: a successful announcement is committed with the mark's clearing.
    /// </summary>
    [Fact]
    public async Task InAShell_TheAnnouncementRunsInAChildScope_AndCommitsWithTheMarksClearing()
    {
        await using var database = await PlanDatabase.CreateAsync();
        var handler = new SwitchableOrderRelease();
        await SeedMarkedCompletePlanAsync(database, "plan-1");

        // Act
        var announced = await AnnounceInShellAsync(database, handler, writesBeforeTheHandler: true);

        // Assert
        await using var reader = database.Store.CreateSession();
        var stored = await new InstallmentPlanStore(reader, new TestClock(_now)).FindByIdAsync("plan-1", TestContext.Current.CancellationToken);

        Assert.True(announced);
        Assert.Equal(1, handler.Released);
        Assert.False(stored.CompletionAnnouncementPending);
        Assert.NotNull(await new TransactionStore(reader, new TestClock(_now)).FindByIdAsync("tx-written-by-handlers", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task InAShell_AFailingAnnouncement_KeepsNothingTheHandlersWrote_AndCountsTheFailure()
    {
        await using var database = await PlanDatabase.CreateAsync();
        var handler = new SwitchableOrderRelease { Fails = true };
        await SeedMarkedCompletePlanAsync(database, "plan-1");

        // Act
        var announced = await AnnounceInShellAsync(database, handler, writesBeforeTheHandler: true);

        // Assert
        await using var reader = database.Store.CreateSession();
        var stored = await new InstallmentPlanStore(reader, new TestClock(_now)).FindByIdAsync("plan-1", TestContext.Current.CancellationToken);

        Assert.False(announced);
        Assert.Equal((true, 1, _now.AddMinutes(15)), (stored.CompletionAnnouncementPending, stored.CompletionAnnouncementAttempts, stored.NextCompletionAnnouncementUtc));
        Assert.Null(await new TransactionStore(reader, new TestClock(_now)).FindByIdAsync("tx-written-by-handlers", TestContext.Current.CancellationToken));
    }

    private static async Task<InstallmentPlan> ReadPlanAsync(PlanDatabase database, TestContextBuilder context, string planId)
    {
        await using var reader = database.Store.CreateSession();

        return await new InstallmentPlanStore(reader, context.Clock).FindByIdAsync(planId, TestContext.Current.CancellationToken);
    }

    private static async Task SeedMarkedCompletePlanAsync(PlanDatabase database, string planId)
    {
        await using var seed = database.Store.CreateSession();
        await new InstallmentPlanStore(seed, new TestClock(_now)).CreateAsync(new InstallmentPlan
        {
            ItemId = planId,
            Title = "Kitchen remodel",
            Currency = "USD",
            TotalAmount = 200m,
            Status = InstallmentPlanStatus.Completed,
            CompletionAnnouncementPending = true,
            ReferenceType = "Order",
            ReferenceId = "order-1",
            CreatedUtc = _now,
        }, TestContext.Current.CancellationToken);
        await seed.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    // Announces a plan from inside a shell scope, as production does, over services whose session Orchard Core's way:
    // committed when its scope ends, canceled when the scope fails. Optionally, a first handler writes a document in the
    // child scope's unit of work before the switchable one runs.
    private static async Task<bool> AnnounceInShellAsync(PlanDatabase database, SwitchableOrderRelease handler, bool writesBeforeTheHandler)
    {
        var clock = new TestClock(_now);
        var shellSettings = new global::OrchardCore.Environment.Shell.ShellSettings { Name = "Default" };
        var shellHost = new Mock<global::OrchardCore.Environment.Shell.IShellHost>();
        var services = new ServiceCollection()
            .AddSingleton(database.Store)
            .AddSingleton<global::OrchardCore.Modules.IClock>(clock)
            .AddSingleton(shellSettings)
            .AddSingleton(shellHost.Object)
            .AddSingleton(typeof(Microsoft.Extensions.Logging.ILogger<>), typeof(NullLogger<>))
            .AddSingleton(typeof(Microsoft.Extensions.Localization.IStringLocalizer<>), typeof(PassThroughStringLocalizer<>))
            .AddSingleton<IPaymentIssueRecorder>(new RecordingPaymentIssues())
            .AddScoped<IInstallmentPlanStore>(provider => new InstallmentPlanStore(provider.GetRequiredService<ISession>(), clock))
            .AddScoped(provider =>
            {
                var session = provider.GetRequiredService<IStore>().CreateSession();

                if (global::OrchardCore.Environment.Shell.Scope.ShellScope.Current is { } scope && provider == scope.ServiceProvider)
                {
                    global::OrchardCore.Environment.Shell.Scope.ShellScope.RegisterBeforeDispose(_ => session.SaveChangesAsync());
                    global::OrchardCore.Environment.Shell.Scope.ShellScope.AddExceptionHandler((_, _) => session.CancelAsync());
                }

                return session;
            });

        if (writesBeforeTheHandler)
        {
            services.AddScoped<IInstallmentPlanEventHandler, WritesInItsUnitOfWork>();
        }

        services.AddSingleton<IInstallmentPlanEventHandler>(handler);

        var provider = services.BuildServiceProvider();
        var shellContext = new global::OrchardCore.Environment.Shell.Builders.ShellContext { Settings = shellSettings, ServiceProvider = provider, IsActivated = true };

        shellHost.Setup(host => host.GetScopeAsync(It.IsAny<global::OrchardCore.Environment.Shell.ShellSettings>())).ReturnsAsync(() => new global::OrchardCore.Environment.Shell.Scope.ShellScope(shellContext));

        var announcer = new InstallmentPlanCompletionAnnouncer(provider.GetRequiredService<IServiceScopeFactory>(), clock, NullLogger<InstallmentPlanCompletionAnnouncer>.Instance, new PassThroughStringLocalizer<InstallmentPlanCompletionAnnouncer>());
        var announced = false;

        await new global::OrchardCore.Environment.Shell.Scope.ShellScope(shellContext).UsingAsync(async _ => announced = await announcer.AnnounceAsync("plan-1", TestContext.Current.CancellationToken));

        return announced;
    }

    // Writes a document in the unit of work the announcement runs in, as the order's release does.
    private sealed class WritesInItsUnitOfWork : IInstallmentPlanEventHandler
    {
        private readonly ISession _session;

        public WritesInItsUnitOfWork(ISession session)
        {
            _session = session;
        }

        public async Task CompletedAsync(InstallmentPlanCompletedContext context, CancellationToken cancellationToken = default)
            => await new TransactionStore(_session, new TestClock(_now)).CreateAsync(new Transaction { ItemId = "tx-written-by-handlers", Title = "Written", Currency = "USD", CreatedUtc = _now, UpdatedUtc = _now }, cancellationToken);
    }

    // The payment issues the announcer records, kept for the test to read.
    private sealed class RecordingPaymentIssues : IPaymentIssueRecorder
    {
        public List<PaymentIssue> Recorded { get; } = [];

        public Task<bool> RecordAsync(PaymentIssue issue, CancellationToken cancellationToken = default)
        {
            Recorded.Add(issue);

            return Task.FromResult(true);
        }
    }

    // The waits between tries, in minutes.
    private static class InstallmentPlanCompletionAnnouncerDelays
    {
        public const int FifteenMinutes = 15;
        public const int ThirtyMinutes = 30;
        public const int TwoHours = 120;
        public const int SixteenHours = 960;
        public const int OneDay = 1440;
    }

    // A plan whose every payment's transaction is paid, as the ledger knows it, and which the plan doesn't know yet.
    private static async Task SeedPaidOffPlanAsync(TestContextBuilder context, string planId, DateTime firstDueUtc)
    {
        var plan = new InstallmentPlan
        {
            ItemId = planId,
            Title = "Kitchen remodel",
            OwnerId = CustomerId,
            Currency = "USD",
            TotalAmount = 200m,
            Status = InstallmentPlanStatus.Active,
            CollectionMethod = InstallmentCollectionMethod.Invoice,
            ReferenceType = "Order",
            ReferenceId = "order-" + planId,
            CreatedUtc = _now.AddDays(-90),
        };

        for (var number = 1; number <= 2; number++)
        {
            var transactionId = $"tx-{planId}-{number}";

            await context.Transactions.CreateAsync(new Transaction
            {
                ItemId = transactionId,
                Title = $"Payment {number}",
                Currency = "USD",
                Amount = 100m,
                TotalAmount = 100m,
                AmountPaid = 100m,
                Status = TransactionStatus.Paid,
                SettledUtc = _now,
                CreatedUtc = _now,
                UpdatedUtc = _now,
            }, TestContext.Current.CancellationToken);

            plan.Payments.Add(new InstallmentPlanPayment { Number = number, Amount = 100m, DueUtc = firstDueUtc.AddDays(30 * (number - 1)), TransactionId = transactionId, Status = InstallmentPaymentStatus.Scheduled });
        }

        await using var seed = context.SqlStore.CreateSession();
        await new InstallmentPlanStore(seed, context.Clock).CreateAsync(plan, TestContext.Current.CancellationToken);
        await seed.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    // One run of the plan sweep, in one scope, as the background task runs it.
    private static async Task RunSweepAsync(TestContextBuilder context, DefaultInstallmentPlanService service)
    {
        var services = new ServiceCollection()
            .AddSingleton(context.PlanStore)
            .AddSingleton<IInstallmentPlanService>(service)
            .AddSingleton(typeof(Microsoft.Extensions.Logging.ILogger<>), typeof(NullLogger<>))
            .BuildServiceProvider();

        await new global::CrestApps.OrchardCore.Subscriptions.Jobs.InstallmentPlanJob().RunAsync(services, TestContext.Current.CancellationToken);
        await context.SqlSession.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    // Releases the order a plan pays for, as Orders does, or fails while told to.
    private sealed class SwitchableOrderRelease : IInstallmentPlanEventHandler
    {
        public bool Fails { get; set; }

        public string FailsFor { get; set; }

        public int Released { get; private set; }

        public int Tries { get; private set; }

        public Task CompletedAsync(InstallmentPlanCompletedContext context, CancellationToken cancellationToken = default)
        {
            Tries++;

            if (Fails || string.Equals(FailsFor, context.Plan.ItemId, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("The order could not be saved.");
            }

            Released++;

            return Task.CompletedTask;
        }
    }

    // A SQLite database with the plan and transaction collections, as the module's migrations create them.
    private sealed class PlanDatabase : IAsyncDisposable
    {
        private readonly string _path;

        private PlanDatabase(string path, IStore store)
        {
            _path = path;
            Store = store;
        }

        public IStore Store { get; }

        public static async Task<PlanDatabase> CreateAsync()
        {
            var path = Path.Combine(Path.GetTempPath(), $"crestapps-plan-announce-{Guid.NewGuid():N}.db");
            var store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={path};Pooling=False"));

            store.RegisterIndexes([new InstallmentPlanIndexProvider(), new TransactionIndexProvider()]);
            await store.InitializeAsync(TestContext.Current.CancellationToken);
            await store.InitializeCollectionAsync(SubscriptionConstants.InstallmentPlanCollectionName, TestContext.Current.CancellationToken);
            await store.InitializeCollectionAsync(TransactionsConstants.CollectionName, TestContext.Current.CancellationToken);

            await using var session = store.CreateSession();
            var transaction = await session.BeginTransactionAsync(TestContext.Current.CancellationToken);
            var schemaBuilder = new SchemaBuilder(store.Configuration, transaction);

            await new InstallmentPlanMigrations { SchemaBuilder = schemaBuilder }.CreateAsync();
            await new TransactionMigrations { SchemaBuilder = schemaBuilder }.CreateAsync();
            await transaction.CommitAsync(TestContext.Current.CancellationToken);

            return new PlanDatabase(path, store);
        }

        public ValueTask DisposeAsync()
        {
            TemporarySqliteDatabase.DisposeAndDelete(Store, _path);

            return ValueTask.CompletedTask;
        }
    }

    private static void PayEveryTransaction(TestContextBuilder context)
    {
        foreach (var transaction in context.Transactions.Transactions)
        {
            transaction.AmountPaid = transaction.TotalAmount;
            transaction.Status = TransactionStatus.Paid;
        }
    }

    [Fact]
    public async Task APlanThatCompletesWithAPaymentCanceled_LeavesTheOrderHeld()
    {
        // Arrange
        var store = new FakeTransactionStore();
        var (order, released, orderHandler) = CreateOrderSettlement(new TestContextBuilder(), store);
        var balance = await SeedOrderBalanceAsync(store, "tx-order", order.ItemId, TransactionStatus.Canceled);
        var plan = CompletedPlan(balance, InstallmentPaymentStatus.Paid, InstallmentPaymentStatus.Canceled);

        // Act
        await orderHandler.CompletedAsync(new InstallmentPlanCompletedContext(plan), TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(order.PaymentSettledUtc);
        released.VerifyNoOtherCalls();
    }

    /// <summary>
    /// The order's other balance of the same purchase, such as the first period of a plan bought with it, is paid after
    /// the installments: the balance the installments replaced was canceled, but counts as paid.
    /// </summary>
    [Fact]
    public async Task AnotherBalanceOfTheOrderPaidAfterThePlan_ReleasesTheOrder()
    {
        // Arrange
        var store = new FakeTransactionStore();
        var (order, released, orderHandler) = CreateOrderSettlement(new TestContextBuilder(), store);
        var balance = await SeedOrderBalanceAsync(store, "tx-order", order.ItemId, TransactionStatus.Canceled);
        var period = await SeedOrderBalanceAsync(store, "tx-period", order.ItemId);

        period.Recurrence = new TransactionRecurrence { CycleNumber = 1, PeriodStartUtc = _now.AddDays(-1) };

        await orderHandler.CompletedAsync(new InstallmentPlanCompletedContext(CompletedPlan(balance, InstallmentPaymentStatus.Paid, InstallmentPaymentStatus.Paid)), TestContext.Current.CancellationToken);
        Assert.Null(order.PaymentSettledUtc);

        // Act
        period.Status = TransactionStatus.Paid;
        await orderHandler.StatusChangedAsync(period, TransactionStatus.Outstanding, TransactionStatus.Paid, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(_now, order.PaymentSettledUtc);
        released.Verify(handler => handler.PaymentSettledAsync(It.IsAny<global::CrestApps.OrchardCore.Orders.Core.Services.OrderPaidContext>(), It.IsAny<CancellationToken>()), Times.Once());
    }

    private static (global::CrestApps.OrchardCore.Orders.Core.Models.Order Order, Mock<global::CrestApps.OrchardCore.Orders.Core.Services.IOrderEventHandler> Released, global::CrestApps.OrchardCore.Orders.Core.Handlers.OrderPaymentSettledTransactionHandler Handler) CreateOrderSettlement(TestContextBuilder context, FakeTransactionStore transactions)
    {
        var order = new global::CrestApps.OrchardCore.Orders.Core.Models.Order
        {
            ItemId = "order-1",
            OrderNumber = "1001",
            Status = global::CrestApps.OrchardCore.Orders.Core.Models.OrderStatus.Paid,
            PaymentDeferred = true,
            Currency = "USD",
        };

        var orders = new Mock<global::CrestApps.OrchardCore.Orders.Core.Services.IOrderStore>();
        orders.Setup(store => store.FindByIdAsync(order.ItemId, It.IsAny<CancellationToken>())).ReturnsAsync(order);

        var released = new Mock<global::CrestApps.OrchardCore.Orders.Core.Services.IOrderEventHandler>();
        var handler = new global::CrestApps.OrchardCore.Orders.Core.Handlers.OrderPaymentSettledTransactionHandler(
            orders.Object,
            transactions,
            [released.Object],
            context.Clock,
            NullLogger<global::CrestApps.OrchardCore.Orders.Core.Handlers.OrderPaymentSettledTransactionHandler>.Instance,
            new PassThroughStringLocalizer<global::CrestApps.OrchardCore.Orders.Core.Handlers.OrderPaymentSettledTransactionHandler>());

        return (order, released, handler);
    }

    // An order's Pay Later balance, as completing the order's checkout records it.
    private static async Task<Transaction> SeedOrderBalanceAsync(FakeTransactionStore store, string id, string orderId, TransactionStatus status = TransactionStatus.Outstanding)
    {
        var transaction = new Transaction
        {
            ItemId = id,
            Title = "Order 1001",
            OwnerId = CustomerId,
            OwnerKind = CustomerOwnerKind.Authenticated,
            ReferenceType = CheckoutReferenceTypes.Order,
            ReferenceId = orderId,
            CheckoutSessionId = "session-order",
            Currency = "USD",
            Amount = 300m,
            TotalAmount = 300m,
            Status = status,
            CreatedUtc = _now,
            UpdatedUtc = _now,
        };

        await store.CreateAsync(transaction, TestContext.Current.CancellationToken);

        return transaction;
    }

    private static InstallmentPlan CompletedPlan(Transaction source, params InstallmentPaymentStatus[] payments)
    {
        var plan = new InstallmentPlan
        {
            ItemId = "plan-1",
            ReferenceType = CheckoutReferenceTypes.Order,
            ReferenceId = source.ReferenceId,
            SourceTransactionId = source.ItemId,
            Status = InstallmentPlanStatus.Completed,
        };

        for (var number = 0; number < payments.Length; number++)
        {
            plan.Payments.Add(new InstallmentPlanPayment { Number = number + 1, Amount = 100m, Status = payments[number] });
        }

        return plan;
    }

    private static async Task<Transaction> SeedSeasonFeeAsync(TestContextBuilder context)
    {
        var transaction = new Transaction
        {
            ItemId = "tx-season-fee",
            Title = "Season fee",
            Source = "club-fees",
            OwnerId = CustomerId,
            OwnerKind = CustomerOwnerKind.Authenticated,
            ReferenceType = "Registration",
            ReferenceId = "reg-1",
            Currency = "USD",
            Amount = 300m,
            TotalAmount = 300m,
            Status = TransactionStatus.Outstanding,
            CreatedUtc = _now,
            UpdatedUtc = _now,
            Properties = new Dictionary<string, object>
            {
                ["season"] = "2027",
            },
        };

        await context.Transactions.CreateAsync(transaction, TestContext.Current.CancellationToken);

        return transaction;
    }

    // The checkout a customer opens to pay the balance, as the settlement handler and the installment step build it.
    private static CheckoutSession SeedSettlementCheckout(TestContextBuilder context, Transaction transaction, string sessionId = "session-customer")
    {
        var session = new CheckoutSession
        {
            SessionId = sessionId,
            ReferenceType = TransactionsConstants.ReferenceTypes.Transaction,
            ReferenceId = transaction.ItemId,
            Status = CheckoutSessionStatus.Pending,
            Currency = transaction.Currency,
            OwnerId = CustomerId,
            SettlesExistingBalance = true,
            CreatedUtc = _now,
            ModifiedUtc = _now,
        };

        session.Steps.Add(new CheckoutFlowStep
        {
            Key = TransactionsConstants.SettlementStepKey,
            Order = 0,
            BillingItems =
            [
                new BillingItem
                {
                    ItemId = transaction.ItemId,
                    Description = transaction.Title,
                    Amount = transaction.TotalAmount,
                    ExcludeFromTax = true,
                },
            ],
        });

        session.Steps.Add(new CheckoutFlowStep
        {
            Key = SubscriptionConstants.InstallmentPlans.CheckoutStepKey,
            Order = 10,
            CollectData = true,
        });

        session.Steps.Add(new CheckoutFlowStep
        {
            Key = CheckoutConstants.PaymentStepKey,
            Order = int.MaxValue,
        });

        context.Engine.Sessions.Seed(session);

        return session;
    }

    private static CreateInstallmentPlanFromTransactionRequest ConvertRequest(Transaction transaction, CheckoutSession checkout)
        => new()
        {
            TransactionId = transaction.ItemId,
            CheckoutSessionId = checkout.SessionId,
            Option = new InstallmentOption
            {
                Id = "3-Monthly",
                InstallmentCount = 3,
                Frequency = InstallmentFrequency.Monthly,
            },
        };

    private static CreateInstallmentPlanRequest CreateRequest()
        => new()
        {
            Title = "Kitchen remodel",
            CustomerUserId = CustomerId,
            Currency = "USD",
            TotalAmount = 1200m,
            DownPaymentAmount = 300m,
            InstallmentCount = 6,
            Frequency = InstallmentFrequency.Monthly,
            FirstDueUtc = new DateTime(2027, 4, 15, 0, 0, 0, DateTimeKind.Utc),
            CollectionMethod = InstallmentCollectionMethod.AutoCharge,
        };

    private static async Task<InstallmentPlan> CreateAndPayDownPaymentAsync(TestContextBuilder context, DefaultInstallmentPlanService service, InstallmentCollectionMethod method = InstallmentCollectionMethod.AutoCharge)
    {
        var request = CreateRequest();
        request.CollectionMethod = method;

        var plan = (await service.CreateAsync(request, TestContext.Current.CancellationToken)).Plan;

        await context.Engine.BeginPaymentAsync(plan.DownPaymentSessionId, new BeginPaymentOptions { ProviderKey = ProviderKey }, TestContext.Current.CancellationToken);
        await context.Engine.TryCompleteAsync(plan.DownPaymentSessionId, TestContext.Current.CancellationToken);

        return plan;
    }

    private static async Task<InstallmentPlan> CreateActivePlanAsync(TestContextBuilder context, DefaultInstallmentPlanService service, InstallmentCollectionMethod method = InstallmentCollectionMethod.AutoCharge)
    {
        var plan = await CreateAndPayDownPaymentAsync(context, service, method);

        await service.ActivateAsync(plan.ItemId, TestContext.Current.CancellationToken);

        Assert.Equal(InstallmentPlanStatus.Active, plan.Status);

        return plan;
    }

    private sealed class TestContextBuilder
    {
        public FakeTransactionStore Transactions { get; } = new();

        public RecordingTransactionEventHandler TransactionEvents { get; } = new();

        public List<ITransactionEventHandler> MoreTransactionEvents { get; } = [];

        public List<IInstallmentPlanEventHandler> PlanEvents { get; } = [];

        public Mock<ISession> Session { get; } = new();

        // With a database, the service runs on a real unit of work over it, and each announcement on a unit of work of
        // its own; otherwise everything runs on the in-memory stores and the mocked session.
        public IStore SqlStore { get; init; }

        public ISession SqlSession { get; private set; }

        public IInstallmentPlanStore PlanStore { get; private set; }

        public RecordingPaymentIssues Issues { get; } = new();

        public InMemoryPaymentAttemptStore Attempts { get; } = new();

        public InMemoryInstallmentPlanStore Plans { get; } = new();

        public TestClock Clock { get; } = new(_now);

        public FixedOffsetLocalClock LocalClock { get; set; }

        public FakePlanCheckoutEngine Engine { get; private set; }

        public Mock<UserManager<IUser>> UserManager { get; } = new(Mock.Of<IUserStore<IUser>>(), null, null, null, null, null, null, null, null);

        public bool HasCardProvider { get; set; } = true;

        public IPaymentMethodOwnerResolver PaymentMethodOwners { get; set; }

        // The transactions with a payment on its way that their schedule doesn't know of, such as one paid by link.
        public HashSet<string> InFlight { get; } = [];

        public ITransactionPayLinkService PayLinks { get; set; }

        // The users who manage the billing of the account Acme.
        public string[] BillingUserIds { get; set; } = [];

        public SavedPaymentMethod KeptCard { get; set; } = new()
        {
            ProviderKey = ProviderKey,
            CustomerReference = "cus_saved",
            PaymentMethodReference = "pm_saved",
            Brand = "visa",
            Last4 = "4242",
        };

        public InstallmentPlanSettings Settings { get; set; } = new();

        public Mock<INotificationService> Notifications { get; } = new();

        public Mock<ISavedPaymentMethodStore> SavedCards { get; } = new();

        public List<MailMessage> GuestMails { get; } = [];

        public FakeChargeService Charges { get; private set; }

        public DefaultInstallmentPlanService Service { get; private set; }

        // As the saved card charge service does when the card declines: one more declined charge, and the next one on
        // the charge's own retry days, or the payment handed over when none is left. Each raises its event.
        public async Task<SavedPaymentMethodChargeResult> DeclineAsync(Transaction transaction, string reason)
        {
            var handler = new InstallmentPlanAutoChargeHandler(Service);
            var charge = transaction.AutoCharge ?? new TransactionAutoCharge { RetryDays = [] };

            charge.Attempts++;
            charge.LastFailure = reason;

            if (charge.GetRetryDelay(charge.Attempts) is { } delay)
            {
                charge.NextAttemptUtc = Clock.UtcNow.Add(delay);
                transaction.AutoCharge = charge;

                await handler.AutoChargeDeclinedAsync(transaction, reason, charge.NextAttemptUtc, TestContext.Current.CancellationToken);

                return new SavedPaymentMethodChargeResult { Transaction = transaction, ChargeStatus = SavedPaymentMethodChargeStatus.Declined, NextAttemptUtc = charge.NextAttemptUtc };
            }

            transaction.AutoCharge = null;
            transaction.AutoCollection = null;

            await handler.AutoChargeAbandonedAsync(transaction, reason, TestContext.Current.CancellationToken);

            return new SavedPaymentMethodChargeResult { Transaction = transaction, ChargeStatus = SavedPaymentMethodChargeStatus.Declined, HandedOver = true };
        }

        // As the saved card charge service does when the charge goes through: the ledger records the payment and its
        // payment handlers run.
        public async Task<SavedPaymentMethodChargeResult> PayAsync(Transaction transaction)
        {
            var amount = transaction.OutstandingAmount;

            transaction.AmountPaid = transaction.TotalAmount;
            transaction.Status = TransactionStatus.Paid;
            transaction.SettledUtc = Clock.UtcNow;
            transaction.AutoCharge = null;

            await new InstallmentPlanTransactionPaymentHandler(Service).PaymentRecordedAsync(new TransactionPaymentRecordedContext(transaction, new TransactionEvent { Amount = amount }), TestContext.Current.CancellationToken);

            return new SavedPaymentMethodChargeResult { Transaction = transaction, ChargeStatus = SavedPaymentMethodChargeStatus.Succeeded };
        }

        public DefaultInstallmentPlanService Build()
        {
            Charges = new FakeChargeService(this);

            Engine = new FakePlanCheckoutEngine(Transactions, Attempts, new InMemoryCheckoutSessionStore());

            var provider = new Mock<ICheckoutPaymentProvider>();
            provider.SetupGet(candidate => candidate.Key).Returns(ProviderKey);
            provider.SetupGet(candidate => candidate.Capabilities).Returns(new PaymentProviderCapabilities
            {
                SupportsOneTimePayments = true,
                SupportsEmbeddedElements = true,
                SupportsSavedPaymentMethods = HasCardProvider,
            });

            var providerResolver = new Mock<ICheckoutPaymentProviderResolver>();
            providerResolver.Setup(resolver => resolver.GetProviders()).Returns([provider.Object]);

            var savedProvider = new Mock<ICheckoutSavedPaymentMethodProvider>();
            savedProvider.SetupGet(candidate => candidate.Key).Returns(ProviderKey);
            savedProvider
                .Setup(candidate => candidate.GetSavedPaymentMethodAsync(It.IsAny<PaymentAttempt>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(() => KeptCard);

            var customer = new User { UserId = CustomerId, UserName = "customer", Email = "customer@example.com" };

            var userService = new Mock<IUserService>();
            userService.Setup(service => service.GetUserByUniqueIdAsync(CustomerId)).ReturnsAsync(customer);
            userService.Setup(service => service.GetUserByUniqueIdAsync(It.IsIn(BillingUserIds))).ReturnsAsync((string userId) => new User { UserId = userId });

            var members = new Mock<IPartyMemberSource>();
            members.SetupGet(source => source.Kind).Returns(PartyKinds.Account);
            members.Setup(source => source.GetMemberUserIdsAsync(_acme, PartyAccess.Billing, It.IsAny<CancellationToken>())).ReturnsAsync(BillingUserIds);

            UserManager.Setup(manager => manager.GetUserIdAsync(It.IsAny<IUser>())).ReturnsAsync((IUser user) => ((User)user).UserId ?? "new-user");
            UserManager.Setup(manager => manager.CreateAsync(It.IsAny<IUser>())).ReturnsAsync(IdentityResult.Success);

            var transactionManager = TransactionManagerFactory.Create(Transactions, [TransactionEvents, .. MoreTransactionEvents]);

            var announcementServices = new ServiceCollection();

            if (SqlStore is null)
            {
                PlanStore = Plans;
                announcementServices.AddSingleton(Session.Object).AddSingleton<IInstallmentPlanStore>(Plans);
            }
            else
            {
                SqlSession = SqlStore.CreateSession();
                PlanStore = new InstallmentPlanStore(SqlSession, Clock);
                announcementServices
                    .AddScoped(_ => SqlStore.CreateSession())
                    .AddScoped<IInstallmentPlanStore>(services => new InstallmentPlanStore(services.GetRequiredService<ISession>(), Clock));
            }

            foreach (var handler in PlanEvents)
            {
                announcementServices.AddSingleton(handler);
            }

            announcementServices.AddSingleton<IPaymentIssueRecorder>(Issues);

            var email = new Mock<IEmailService>();
            email
                .Setup(service => service.SendAsync(It.IsAny<MailMessage>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .Callback((MailMessage message, string _, CancellationToken _) => GuestMails.Add(message))
                .ReturnsAsync(global::OrchardCore.Infrastructure.Result.Success());

            var inFlight = new Mock<IPaymentsInFlight>();
            inFlight
                .Setup(payments => payments.FindAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((string transactionId, CancellationToken _) => InFlight.Contains(transactionId) ? new PaymentAttempt { ItemId = "attempt-1" } : null);

            var membership = new PartyMembershipService([members.Object]);

            Service = new DefaultInstallmentPlanService(
                PlanStore,
                transactionManager,
                Engine,
                Engine.Sessions,
                providerResolver.Object,
                [savedProvider.Object],
                Attempts,
                new TransactionSettlementService(
                    transactionManager,
                    new ServiceCollection().BuildServiceProvider(),
                    Clock,
                    NullLogger<TransactionSettlementService>.Instance,
                    new PassThroughStringLocalizer<TransactionSettlementService>()),
                new CheckoutInvoiceBuilder(
                    SiteServiceFactory.Create(Settings),
                    new DefaultCheckoutDiscountService([], NullLogger<DefaultCheckoutDiscountService>.Instance),
                    new NullCheckoutTaxService()),
                new InstallmentPlanCustomerResolver(UserManager.Object, userService.Object, new PassThroughStringLocalizer<InstallmentPlanCustomerResolver>()),
                new InstallmentPlanCompletionAnnouncer(announcementServices.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), Clock, NullLogger<InstallmentPlanCompletionAnnouncer>.Instance, new PassThroughStringLocalizer<InstallmentPlanCompletionAnnouncer>()),
                new LocalLock(NullLogger<LocalLock>.Instance),
                SiteServiceFactory.Create(Settings),
                new HttpContextAccessor(),
                TestCustomerOwnerNotifier.Create(Notifications.Object, userService.Object, services: new ServiceCollection().AddSingleton(email.Object).BuildServiceProvider()),
                SqlSession ?? Session.Object,
                Clock,
                NullLogger<DefaultInstallmentPlanService>.Instance,
                new PassThroughStringLocalizer<DefaultInstallmentPlanService>(),
                savedPaymentMethodStore: SavedCards.Object,
                localClock: LocalClock,
                chargeService: Charges,
                paymentMethodOwnerResolver: PaymentMethodOwners,
                membership: membership,
                paymentsInFlight: inFlight.Object,
                payLinks: PayLinks,
                unreachablePayers: new DefaultUnreachablePayerReporter(
                    transactionManager,
                    new ServiceCollection().AddSingleton<IPaymentIssueRecorder>(Issues).AddSingleton<IPartyMembershipService>(membership).BuildServiceProvider(),
                    Clock,
                    new PassThroughStringLocalizer<DefaultUnreachablePayerReporter>()));

            return Service;
        }
    }

    /// <summary>
    /// The saved card charge service as the plan sees it: schedules replace the transaction's charge, and a charge runs
    /// <see cref="OnCharge"/> (by default it goes through).
    /// </summary>
    private sealed class FakeChargeService : ISavedPaymentMethodChargeService
    {
        private readonly TestContextBuilder _context;

        public FakeChargeService(TestContextBuilder context)
        {
            _context = context;
        }

        public List<SavedPaymentMethodChargeRequest> Scheduled { get; } = [];

        public List<string> Charged { get; } = [];

        public List<string> Canceled { get; } = [];

        public Func<Transaction, Task<SavedPaymentMethodChargeResult>> OnCharge { get; set; }

        public Task<SavedPaymentMethodChargeResult> ScheduleAsync(string transactionId, string savedPaymentMethodId, DateTime chargeOnUtc, CancellationToken cancellationToken = default)
            => ScheduleAsync(new SavedPaymentMethodChargeRequest { TransactionId = transactionId, SavedPaymentMethodId = savedPaymentMethodId, ChargeOnUtc = chargeOnUtc }, cancellationToken);

        public async Task<SavedPaymentMethodChargeResult> ScheduleAsync(SavedPaymentMethodChargeRequest request, CancellationToken cancellationToken = default)
        {
            Scheduled.Add(request);

            var transaction = await _context.Transactions.FindByIdAsync(request.TransactionId, cancellationToken);

            transaction.AutoCharge = new TransactionAutoCharge
            {
                SavedPaymentMethodId = request.SavedPaymentMethodId,
                SourceSessionId = request.SourceSessionId,
                RetryDays = request.RetryDays,
                NextAttemptUtc = request.ChargeOnUtc,
            };

            return new SavedPaymentMethodChargeResult { Transaction = transaction };
        }

        public async Task<SavedPaymentMethodChargeResult> ChargeAsync(string transactionId, CancellationToken cancellationToken = default)
        {
            Charged.Add(transactionId);

            var transaction = await _context.Transactions.FindByIdAsync(transactionId, cancellationToken);

            return await (OnCharge ?? _context.PayAsync)(transaction);
        }

        public Task<int> ChargeDueAsync(DateTime utcNow, CancellationToken cancellationToken = default)
            => Task.FromResult(0);

        public async Task<SavedPaymentMethodChargeResult> CancelAsync(string transactionId, CancellationToken cancellationToken = default)
        {
            Canceled.Add(transactionId);

            var transaction = await _context.Transactions.FindByIdAsync(transactionId, cancellationToken);

            transaction.AutoCharge = null;
            transaction.AutoCollection = null;

            return new SavedPaymentMethodChargeResult { Transaction = transaction };
        }
    }
}
