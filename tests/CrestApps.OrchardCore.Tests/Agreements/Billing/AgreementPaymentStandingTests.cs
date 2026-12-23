using System.Security.Claims;
using CrestApps.Core;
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

    private static async Task RunAsync(AgreementBillingKit kit, Func<IInvoiceCommandService, Task<InvoiceCommandResult>> command)
    {
        var result = await kit.Harness.RunAsync(command);
        Assert.True(result.Succeeded, string.Join(" ", result.Errors));
    }
}
