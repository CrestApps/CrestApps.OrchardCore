using System.Text.Json;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Invoicing.AI;
using CrestApps.OrchardCore.Invoicing.Core.Indexes;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Migrations;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.Tests.Invoicing.AI;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Invoicing;

/// <summary>
/// An invoice that was split into parts is late as soon as one part is, in every list, tool and e-mail. Its late fee counts
/// what the parts still owe, and its e-mails link to the part to pay now, because the parts replaced the invoice's own debt.
/// </summary>
public sealed class InvoicesPaidInPartsTests
{
    private static readonly DateOnly _today = DateOnly.FromDateTime(InvoicingTestHarness.Now);

    [Fact]
    public async Task ALateFee_IsAPercentOfWhatThePartsStillOwe()
    {
        // Arrange: $30 and $70, both late, and the first one is paid.
        await using var harness = await CreateAsync();
        await AddPercentPolicyAsync(harness, 10m);
        var invoice = await IssueAsync(harness, (-40, 30m), (-10, 70m));
        await PayAsync(harness, invoice.Schedule[0].TransactionId, 30m);

        // Act
        var due = await harness.InScopeAsync(services => services.GetRequiredService<ILateFeeService>().ListDueFeesAsync(invoice.ItemId, _today, TestContext.Current.CancellationToken));
        var made = await SweepAsync(harness);

        // Assert: what is due is what is then charged.
        var fee = Assert.Single(due);
        Assert.Equal((1, 7m, 70m), (fee.Step, fee.Amount, fee.Owed));
        Assert.Equal(1, made);
        Assert.Equal(7m, Assert.Single(await DebitNotesAsync(harness, invoice.ItemId)).Totals.Total);
    }

    [Fact]
    public async Task NoLateFee_IsCharged_BeforeTheLastPartIsLate_OrWhileAPartIsBeingPaid()
    {
        // Arrange
        var paymentsInFlight = new Mock<IPaymentsInFlight>();
        await using var harness = await CreateAsync(services => services.AddSingleton(paymentsInFlight.Object));
        await AddPercentPolicyAsync(harness, 10m);
        var running = await IssueAsync(harness, (-10, 30m), (20, 70m));
        var beingPaid = await IssueAsync(harness, (-40, 30m), (-10, 70m));
        paymentsInFlight
            .Setup(payments => payments.FindAsync(beingPaid.Schedule[1].TransactionId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PaymentAttempt { ItemId = "attempt-1" });

        // Act
        var made = await SweepAsync(harness);

        // Assert
        Assert.Equal(0, made);
        Assert.Empty(await DebitNotesAsync(harness, running.ItemId));
        Assert.Empty(await DebitNotesAsync(harness, beingPaid.ItemId));
    }

    [Fact]
    public async Task ALateFee_IsCharged_HoweverManyOverdueInvoicesComeFirst()
    {
        // Arrange: 200 overdue invoices that get no fee are listed before the one that does.
        await using var harness = await CreateAsync();
        await AddPercentPolicyAsync(harness, 10m);
        var invoice = await IssueAsync(harness, (-40, 30m), (-10, 70m));
        await harness.InScopeAsync(async services =>
        {
            var session = services.GetRequiredService<ISession>();

            for (var number = 0; number < 200; number++)
            {
                await session.SaveAsync(new Invoice
                {
                    ItemId = $"exempt-{number}",
                    Status = InvoiceStatus.Open,
                    AmountDue = 10m,
                    Currency = "USD",
                    DueDate = _today.AddDays(-5),
                    IssuedUtc = InvoicingTestHarness.Now,
                    LateFeesExempt = true,
                    CreatedUtc = InvoicingTestHarness.Now.AddDays(1),
                }, collection: InvoicingConstants.CollectionName, cancellationToken: TestContext.Current.CancellationToken);
            }

            return true;
        });

        // Act
        var made = await SweepAsync(harness);

        // Assert
        Assert.Equal(1, made);
        Assert.Single(await DebitNotesAsync(harness, invoice.ItemId));
    }

    [Fact]
    public async Task AnEmail_LinksToTheOldestPartStillOwed_AndAReminderAsksForAllThatIsDueToday()
    {
        // Arrange: $20 paid, $30 late, $10 due today and $40 due later.
        var linked = new List<string>();
        var payLinks = new Mock<ITransactionPayLinkService>();
        payLinks
            .Setup(links => links.CreatePayUrlAsync(It.IsAny<Transaction>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Transaction transaction, CancellationToken _) =>
            {
                linked.Add(transaction.ItemId);

                return "https://shop.example/pay/" + transaction.ItemId;
            });
        await using var harness = await CreateAsync(services => services.AddSingleton(payLinks.Object));
        var invoice = await IssueAsync(harness, (-20, 20m), (-5, 30m), (0, 10m), (30, 40m));
        await PayAsync(harness, invoice.Schedule[0].TransactionId, 20m);

        // Act
        var sent = await harness.InScopeAsync(services => services.GetRequiredService<IInvoiceSender>().SendAsync(new InvoiceSendRequest { InvoiceId = invoice.ItemId, IsReminder = true }, TestContext.Current.CancellationToken));

        // Assert
        Assert.True(sent.Succeeded, string.Join(" ", sent.Errors));
        Assert.Equal(invoice.Schedule[1].TransactionId, Assert.Single(linked));
        Assert.Contains("USD 40.00 of the invoice is due later.", harness.Emails[^1].Content.Text, StringComparison.Ordinal);
        Assert.Contains($"USD 40.00 of invoice {invoice.Number} is still to be paid", harness.Emails[^1].Content.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnEmail_LinksToAPartThatIsPaidInPart()
    {
        // Arrange: $10 of the first $30 is paid.
        var linked = new List<string>();
        var payLinks = new Mock<ITransactionPayLinkService>();
        payLinks
            .Setup(links => links.CreatePayUrlAsync(It.IsAny<Transaction>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Transaction transaction, CancellationToken _) =>
            {
                linked.Add(transaction.ItemId);

                return "https://shop.example/pay/" + transaction.ItemId;
            });
        await using var harness = await CreateAsync(services => services.AddSingleton(payLinks.Object));
        var invoice = await IssueAsync(harness, (-5, 30m), (30, 70m));
        await PayAsync(harness, invoice.Schedule[0].TransactionId, 10m);

        // Act
        var sent = await harness.InScopeAsync(services => services.GetRequiredService<IInvoiceSender>().SendAsync(new InvoiceSendRequest { InvoiceId = invoice.ItemId, IsReminder = true }, TestContext.Current.CancellationToken));

        // Assert
        Assert.True(sent.Succeeded, string.Join(" ", sent.Errors));
        Assert.Equal(invoice.Schedule[0].TransactionId, Assert.Single(linked));
    }

    [Fact]
    public async Task APartCanceledAfterSomeOfItWasPaid_TakesNothingOffWhatTheOthersOwe()
    {
        // Arrange: $10 of the first $30 is paid, then the rest of that part is canceled.
        await using var harness = await CreateAsync();
        var invoice = await IssueAsync(harness, (10, 30m), (40, 70m));
        await PayAsync(harness, invoice.Schedule[0].TransactionId, 10m);

        // Act
        await harness.InScopeAsync(async services =>
        {
            var transactions = services.GetRequiredService<ITransactionManager>();
            var part = await transactions.FindByIdAsync(invoice.Schedule[0].TransactionId, TestContext.Current.CancellationToken);
            part.Status = TransactionStatus.Canceled;
            await transactions.UpdateAsync(part, cancellationToken: TestContext.Current.CancellationToken);
            services.GetRequiredService<IInvoiceLedgerSyncScheduler>().Schedule(part.ItemId);

            return true;
        });

        // Assert
        var after = await harness.FindInvoiceAsync(invoice.ItemId);
        Assert.Equal((10m, 70m), (after.AmountPaid, after.AmountDue));
    }

    [Fact]
    public async Task TheTools_SayTheInvoiceIsOverdue_WithTheDayOfTheLatePart()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var context = new InvoicingLifecycleToolContext();
        var invoice = await IssueAsync(harness, (-10, 30m), (20, 70m));
        var lateDay = _today.AddDays(-10).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

        // Act
        var found = InvoicingLifecycleToolContext.Parse(await context.InvokeAsync(harness, new FindInvoicesTool(), new() { ["status"] = "overdue" }));
        var read = InvoicingLifecycleToolContext.Parse(await context.InvokeAsync(harness, new GetInvoiceTool(), new() { ["invoice"] = invoice.Number }));

        // Assert
        var listed = Assert.Single(found.GetProperty("invoices").EnumerateArray());
        Assert.Equal((true, lateDay), (listed.GetProperty("overdue").GetBoolean(), listed.GetProperty("dueDate").GetString()));
        Assert.Contains($"\"dueDate\":\"{lateDay}\"", JsonSerializer.Serialize(read), StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheUpgrade_IndexesAnOpenInvoiceAgain_WithTheDayOfItsOldestPartStillOwed()
    {
        // Arrange: a row written before the index held the day of a part, of an invoice that doesn't know its first part is paid.
        await using var harness = await CreateAsync();
        var invoice = await IssueAsync(harness, (-30, 20m), (-10, 10m), (20, 70m));
        await PayAsync(harness, invoice.Schedule[0].TransactionId, 20m);
        await harness.InScopeAsync(async services =>
        {
            var invoices = services.GetRequiredService<IInvoiceStore>();
            var stored = await invoices.FindByIdAsync(invoice.ItemId, TestContext.Current.CancellationToken);
            stored.Schedule[0].OutstandingAmount = 20m;
            await invoices.UpdateAsync(stored, TestContext.Current.CancellationToken);

            return true;
        });
        await harness.InScopeAsync(async services =>
        {
            var session = services.GetRequiredService<ISession>();
            var transaction = await session.BeginTransactionAsync(TestContext.Current.CancellationToken);
            await using var command = transaction.Connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = $"UPDATE {InvoicingConstants.CollectionName}_{nameof(InvoiceIndex)} SET DueDate = '2099-01-01'";
            Assert.Equal(1, await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken));

            return true;
        });
        var before = await FindOverdueAsync();

        // Act
        await harness.InScopeAsync(async services =>
        {
            var step = new InvoicePartDueDatesStep(services.GetRequiredService<ISession>(), services.GetRequiredService<InvoiceLedgerSync>(), NullLogger<InvoicePartDueDatesStep>.Instance);

            Assert.Equal(InvoicePartDueDatesStep.StepName, step.Name);

            return await step.RunAsync(new ResumableStepContext(), TestContext.Current.CancellationToken);
        });
        var after = await FindOverdueAsync();

        // Assert
        Assert.Empty(before);
        var upgraded = Assert.Single(after);
        Assert.Equal(invoice.ItemId, upgraded.ItemId);
        Assert.Equal(0m, upgraded.Schedule[0].OutstandingAmount);

        async Task<IEnumerable<Invoice>> FindOverdueAsync()
            => (await harness.InScopeAsync(services => services.GetRequiredService<IInvoiceStore>().PageAsync(1, 10, new InvoiceQuery { OverdueOn = _today }, TestContext.Current.CancellationToken))).Entries;
    }

    private static Task<InvoicingTestHarness> CreateAsync(Action<IServiceCollection> configureServices = null)
        => InvoicingTestHarness.CreateAsync(configureServices: services =>
        {
            services.AddScoped<IInstallmentPlanService, FakeSchedulePlanService>();
            configureServices?.Invoke(services);
        });

    // A $100 invoice issued 60 days ago, with parts due the given days from today.
    private static async Task<Invoice> IssueAsync(InvoicingTestHarness harness, params (int Days, decimal Amount)[] parts)
    {
        var draft = await harness.CreateDraftAsync(invoice =>
        {
            invoice.BillTo = new DocumentParty { Party = new PartyRef(PartyKinds.User, "u-parts"), Contact = new ContactInfo { Name = "Fabrikam Ltd.", Email = "ap@fabrikam.example" } };
            invoice.IssueDate = _today.AddDays(-60);
            invoice.Schedule = [.. parts.Select(part => new InvoiceInstallment { DueDate = _today.AddDays(part.Days), Amount = part.Amount })];
        });
        var issued = await harness.RunAsync(commands => commands.IssueAsync(draft.ItemId, TestContext.Current.CancellationToken));

        Assert.True(issued.Succeeded, string.Join(" ", issued.Errors));

        return await harness.FindInvoiceAsync(draft.ItemId);
    }

    private static async Task PayAsync(InvoicingTestHarness harness, string transactionId, decimal amount)
    {
        var paid = await harness.OnLedgerAsync(ledger => ledger.RecordOfflinePaymentAsync(transactionId, amount, "check", null, TestContext.Current.CancellationToken));

        Assert.True(paid.Succeeded, string.Join(" ", paid.Errors));
    }

    private static Task<int> SweepAsync(InvoicingTestHarness harness)
        => harness.InScopeAsync(services => services.GetRequiredService<ILateFeeService>().AssessDueAsync(_today, TestContext.Current.CancellationToken));

    private static Task<IReadOnlyList<Invoice>> DebitNotesAsync(InvoicingTestHarness harness, string invoiceId)
        => harness.InScopeAsync(services => services.GetRequiredService<ILateFeeService>().ListDebitNotesAsync(invoiceId, TestContext.Current.CancellationToken));

    private static Task<LateFeePolicy> AddPercentPolicyAsync(InvoicingTestHarness harness, decimal percent)
        => harness.InScopeAsync(async services =>
        {
            var manager = services.GetRequiredService<ILateFeePolicyManager>();
            var policy = await manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

            policy.Name = "Late fee";
            policy.Kind = LateFeeKind.Percent;
            policy.Percent = percent;
            await manager.CreateAsync(policy, TestContext.Current.CancellationToken);

            return policy;
        });
}
