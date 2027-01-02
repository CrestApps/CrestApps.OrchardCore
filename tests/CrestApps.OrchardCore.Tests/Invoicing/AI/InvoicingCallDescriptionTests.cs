using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.AI.Calls;
using CrestApps.OrchardCore.Invoicing.AI;
using CrestApps.OrchardCore.Invoicing.AI.Calls;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Invoicing.AI;

/// <summary>
/// The sentence on the approval card of an invoice tool names the invoice, the customer and the amount from the records, and
/// says so when the call will be refused, whatever the chat said about it.
/// </summary>
public sealed class InvoicingCallDescriptionTests
{
    private static readonly DateOnly _today = DateOnly.FromDateTime(InvoicingTestHarness.Now);

    private static readonly PartyRef _customer = new(PartyKinds.Customer, "customer-1");

    [Theory]
    [InlineData(VoidInvoiceTool.TheName, 100, "USD", "Void invoice {0} of Fabrikam Ltd.: $100.00 USD will no longer be owed. This can't be undone.")]
    [InlineData(VoidInvoiceTool.TheName, 90, "USD", "This will be refused: invoice {0} still owes $100.00 USD, and the amount given does not fit that.")]
    [InlineData(VoidInvoiceTool.TheName, 100, "EUR", "This will be refused: invoice {0} still owes $100.00 USD, and the amount given does not fit that.")]
    [InlineData(WriteOffInvoiceTool.TheName, 100, "USD", "Write off invoice {0} of Fabrikam Ltd.: the $100.00 USD still owed is given up as uncollectible.")]
    [InlineData(RecordInvoicePaymentTool.TheName, 40, "usd", "Record that Fabrikam Ltd. paid $40.00 USD outside the site on invoice {0}, which then still owes $60.00 USD.")]
    [InlineData(RecordInvoicePaymentTool.TheName, 140, "USD", "This will be refused: invoice {0} still owes $100.00 USD, and the amount given does not fit that.")]
    [InlineData(SendInvoiceReminderTool.ToolName, 0, null, "E-mail Fabrikam Ltd. at ap@fabrikam.example a reminder of invoice {0}, which still owes $100.00 USD.")]
    [InlineData(IssueInvoiceTool.TheName, 0, null, "This will be refused: only a draft can be issued, and the invoice for Fabrikam Ltd. of $100.00 USD is issued.")]
    public async Task ACallOnAnIssuedInvoice_IsSaidWithItsNumberAndAmount(string toolName, int amount, string currency, string expected)
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var invoice = await InvoicingLifecycleToolContext.IssueInvoiceAsync(harness);

        // Act
        var said = await DescribeAsync<InvoiceCallDescriber>(harness, toolName, new() { ["invoice"] = invoice.Number, ["amount"] = (decimal)amount, ["currency"] = currency });

        // Assert
        Assert.Equal(string.Format(System.Globalization.CultureInfo.InvariantCulture, expected, invoice.Number), said);
    }

    [Theory]
    [InlineData(IssueInvoiceTool.TheName, "send", true, "Issue the draft invoice for Fabrikam Ltd. of $100.00 USD and e-mail it to ap@fabrikam.example. They owe it from then on.")]
    [InlineData(IssueInvoiceTool.TheName, "send", false, "Issue the draft invoice for Fabrikam Ltd. of $100.00 USD. They owe it from then on. It is not e-mailed.")]
    [InlineData(IssueInvoiceTool.TheName, "submitForApproval", true, "Submit the draft invoice for Fabrikam Ltd. of $100.00 USD for approval. Someone else approves it before it is issued.")]
    [InlineData(DeleteDraftInvoiceTool.TheName, "send", false, "Delete the draft invoice for Fabrikam Ltd. of $100.00 USD. This can't be undone.")]
    [InlineData(DecideInvoiceApprovalTool.TheName, "send", false, "This will be refused: only an invoice that waits for approval can be approved or rejected, and the invoice for Fabrikam Ltd. of $100.00 USD is a draft.")]
    public async Task ACallOnADraft_IsSaidWithItsCustomerAndTotal(string toolName, string argument, bool value, string expected)
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var draft = await harness.CreateDraftAsync(invoice => invoice.Totals = new DocumentTotals { Total = 100m });

        // Act
        var said = await DescribeAsync<InvoiceCallDescriber>(harness, toolName, new() { ["invoice"] = draft.ItemId, [argument] = value });
        var unknown = await DescribeAsync<InvoiceCallDescriber>(harness, toolName, new() { ["invoice"] = "INV-9" });

        // Assert
        Assert.Equal(expected, said);
        Assert.Equal("This will be refused: no invoice has the number or id 'INV-9'.", unknown);
    }

    [Theory]
    [InlineData(IssueInvoiceTool.TheName, "charges", "This will be refused: issuing the invoice for Fabrikam Ltd. of $100.00 USD charges the customer's saved payment method, which is done on its page.")]
    [InlineData(IssueInvoiceTool.TheName, "revises", "This will be refused: the invoice for Fabrikam Ltd. of $100.00 USD revises another one, and issuing it voids that one, which is done on its page.")]
    [InlineData(VoidInvoiceTool.TheName, "paid", "This will be refused: something was paid on invoice {0}, so it can't be voided.")]
    [InlineData(VoidInvoiceTool.TheName, "credited", "This will be refused: a credit note was issued for invoice {0}, so it can't be voided.")]
    [InlineData(WriteOffInvoiceTool.TheName, "parts", "This will be refused: invoice {0} is paid in parts, so this is done on one of its parts.")]
    public async Task WhatTheToolRefuses_IsSaidOnTheCard(string toolName, string how, string expected)
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var isDraft = how is "charges" or "revises";
        var invoice = isDraft
            ? await harness.CreateDraftAsync(draft =>
            {
                draft.Totals = new DocumentTotals { Total = 100m };
                draft.AutoCharge = how == "charges";
                draft.RevisionOfId = how == "revises" ? "invoice-0" : null;
            })
            : await InvoicingLifecycleToolContext.IssueInvoiceAsync(harness);

        if (!isDraft)
        {
            await harness.InScopeAsync(async services =>
            {
                var invoices = services.GetRequiredService<IInvoiceStore>();
                var stored = await invoices.FindByIdAsync(invoice.ItemId, TestContext.Current.CancellationToken);
                stored.AmountPaid = how == "paid" ? 10m : 0m;
                stored.AmountCredited = how == "credited" ? 10m : 0m;
                stored.InstallmentPlanId = how == "parts" ? "plan-1" : null;
                await invoices.UpdateAsync(stored, TestContext.Current.CancellationToken);

                return true;
            });
        }

        // Act
        var said = await DescribeAsync<InvoiceCallDescriber>(harness, toolName, new() { ["invoice"] = invoice.ItemId, ["amount"] = 100m, ["currency"] = "USD" });

        // Assert
        Assert.Equal(string.Format(System.Globalization.CultureInfo.InvariantCulture, expected, invoice.Number), said);
    }

    [Theory]
    [InlineData("approve", "Approve the invoice for Fabrikam Ltd. of $100.00 USD. That issues it.")]
    [InlineData("reject", "Reject the invoice for Fabrikam Ltd. of $100.00 USD. It becomes a draft again.")]
    [InlineData("maybe", null)]
    public async Task ADecisionOnAnApproval_SaysWhatFollows(string decision, string expected)
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync(new InvoicingSettings { ApprovalThreshold = 50m });
        var draft = await harness.CreateDraftAsync();
        var submitted = await harness.RunAsync(commands => commands.SubmitForApprovalAsync(draft.ItemId, "pat", TestContext.Current.CancellationToken));
        Assert.True(submitted.Succeeded, string.Join(" ", submitted.Errors));

        // Act
        var said = await DescribeAsync<InvoiceCallDescriber>(harness, DecideInvoiceApprovalTool.TheName, new() { ["invoice"] = draft.ItemId, ["decision"] = decision });

        // Assert
        Assert.Equal(expected, said);
    }

    [Fact]
    public async Task ALateFee_IsSaidWithItsAmount_AndWhenNoneIsDue()
    {
        // Arrange: 10% of $100, ten days late.
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var onTime = await InvoicingLifecycleToolContext.IssueInvoiceAsync(harness);
        var late = await InvoicingLifecycleToolContext.IssueInvoiceAsync(harness, invoice =>
        {
            invoice.IssueDate = _today.AddDays(-40);
            invoice.DueDate = _today.AddDays(-10);
        });
        await harness.InScopeAsync(async services =>
        {
            var policies = services.GetRequiredService<ILateFeePolicyManager>();
            var policy = await policies.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

            policy.Name = "Late fee";
            policy.Kind = LateFeeKind.Percent;
            policy.Percent = 10m;
            await policies.CreateAsync(policy, TestContext.Current.CancellationToken);

            return true;
        });

        // Act
        var fee = await DescribeAsync<CollectionsCallDescriber>(harness, AssessLateFeeTool.TheName, new() { ["invoice"] = late.Number });
        var none = await DescribeAsync<CollectionsCallDescriber>(harness, AssessLateFeeTool.TheName, new() { ["invoice"] = onTime.Number });

        // Assert
        Assert.Equal($"Charge Fabrikam Ltd. a late fee of $10.00 USD before tax on invoice {late.Number}, which still owes $100.00 USD.", fee);
        Assert.Equal($"No late fee is due on invoice {onTime.Number} now, so nothing will be charged.", none);
    }

    [Fact]
    public async Task ACreditNote_IsSaidWithWhereItsMoneyGoes_AndRefusedWithAnotherTotal()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var invoice = await InvoicingLifecycleToolContext.IssueInvoiceAsync(harness);
        await harness.InScopeAsync(async services =>
        {
            await services.GetRequiredService<ICreditNoteStore>().CreateAsync(new CreditNote
            {
                ItemId = "credit-1",
                InvoiceId = invoice.ItemId,
                InvoiceNumber = invoice.Number,
                Currency = "USD",
                Disposition = CreditNoteDisposition.ReduceBalance,
                Totals = new DocumentTotals { Total = 40m },
            }, TestContext.Current.CancellationToken);

            return true;
        });

        // Act
        var said = await DescribeAsync<CreditNoteCallDescriber>(harness, IssueCreditNoteTool.TheName, Call(40m));
        var other = await DescribeAsync<CreditNoteCallDescriber>(harness, IssueCreditNoteTool.TheName, Call(4m));

        // Assert
        Assert.Equal($"Issue a credit note of $40.00 USD on invoice {invoice.Number}: Fabrikam Ltd. owes that much less. This can't be undone.", said);
        Assert.Equal($"This will be refused: the draft credit note on invoice {invoice.Number} is for $40.00 USD, and the call says something else.", other);

        static Dictionary<string, object> Call(decimal total)
            => new() { ["creditNoteId"] = "credit-1", ["total"] = total, ["currency"] = "USD", ["disposition"] = "ReduceBalance" };
    }

    [Fact]
    public async Task ARecurringPlan_IsSaidWithWhatItBillsFromWhen_AndTheRunWithItsInvoices()
    {
        // Arrange: a plan that owes an invoice since November 1.
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var planId = await harness.InScopeAsync(async services =>
        {
            var plans = services.GetRequiredService<IRecurringPlanManager>();
            var plan = await plans.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

            plan.Name = "Hosting";
            plan.Rule = "FREQ=MONTHLY";
            plan.StartDate = new DateOnly(2026, 11, 1);
            plan.Mode = RecurringPlanMode.IssueAndSend;
            plan.Currency = "USD";
            plan.BillTo = new DocumentParty { Party = _customer, Contact = new ContactInfo { Name = "Fabrikam Ltd.", Email = "ap@fabrikam.example" } };
            plan.Lines.Add(new DocumentLine { Id = "line-1", Name = "Hosting", Quantity = 1m, UnitPrice = 100m });
            await plans.CreateAsync(plan, TestContext.Current.CancellationToken);

            return plan.ItemId;
        });
        Dictionary<string, object> thePlan = new() { ["planId"] = planId };

        // Act
        var start = await DescribeAsync<RecurringPlanCallDescriber>(harness, ActivateRecurringPlanTool.TheName, thePlan);
        var tooEarly = await DescribeAsync<RecurringPlanCallDescriber>(harness, RunRecurringPlanNowTool.TheName, thePlan);
        var nothingDue = await DescribeAsync<RecurringPlanCallDescriber>(harness, RunRecurringPlanNowTool.TheName, []);
        var context = new InvoicingCreditToolContext();
        var preview = InvoicingLifecycleToolContext.Parse(await context.InvokeAsync(harness, new PreviewRecurringPlanTool(), new() { ["planId"] = planId, ["action"] = "activate" }));
        InvoicingLifecycleToolContext.Parse(await context.InvokeAsync(harness, new ActivateRecurringPlanTool(), new() { ["planId"] = planId, ["previewToken"] = preview.GetProperty("previewToken").GetString() }));
        var run = await DescribeAsync<RecurringPlanCallDescriber>(harness, RunRecurringPlanNowTool.TheName, []);
        var cancel = await DescribeAsync<RecurringPlanCallDescriber>(harness, CancelRecurringPlanTool.TheName, thePlan);
        var invoices = await harness.InScopeAsync(services => services.GetRequiredService<IInvoiceManager>().PageAsync(1, 10, new InvoiceQuery(), TestContext.Current.CancellationToken));

        // Assert: saying it makes nothing.
        Assert.Equal($"Start to bill Fabrikam Ltd. with the recurring plan 'Hosting'. Its first run, on {new DateOnly(2026, 11, 1):d}, bills $100.00 USD. Each run issues and e-mails an invoice, and nobody is asked again.", start);
        Assert.Equal("This will be refused: the recurring plan 'Hosting' is not active, so it makes no invoices.", tooEarly);
        Assert.Equal("No recurring invoice is due now, so nothing will be billed.", nothingDue);
        Assert.Equal("Make the 1 recurring invoice that is due for Fabrikam Ltd.: $100.00 USD.", run);
        Assert.Equal("Cancel the recurring plan 'Hosting' of Fabrikam Ltd. for good. It makes no more invoices, and the ones it made are still owed.", cancel);
        Assert.Empty(invoices.Entries);
    }

    private static Task<string> DescribeAsync<TDescriber>(InvoicingTestHarness harness, string toolName, Dictionary<string, object> values)
        where TDescriber : IAIToolCallDescriber
        => harness.InScopeAsync(services => ActivatorUtilities.CreateInstance<TDescriber>(services)
            .DescribeAsync(toolName, new AIFunctionArguments(values) { Services = services }, TestContext.Current.CancellationToken)
            .AsTask());
}
