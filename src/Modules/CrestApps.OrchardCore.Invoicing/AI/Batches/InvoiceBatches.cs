using System.Text.Json;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Invoicing.AI.Calls;
using CrestApps.OrchardCore.Invoicing.Core;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.YesSql.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Invoicing.AI.Batches;

/// <summary>
/// Checks the invoices of a list one by one, and acts on a list a person was asked about: an invoice that changed since is
/// left out and reported, and the others go on.
/// </summary>
internal static class InvoiceBatches
{
    /// <summary>
    /// The most invoices of a list, so that a person can still read what they allow.
    /// </summary>
    public const int MaxLines = 50;

    /// <summary>
    /// What the tokens are for.
    /// </summary>
    public const string Purpose = "invoice-batch";

    /// <summary>
    /// Checks whether an invoice can be on the list, and writes its line.
    /// </summary>
    /// <param name="services">The services of the tool call.</param>
    /// <param name="action">What is done to it.</param>
    /// <param name="invoice">The invoice as it is now.</param>
    /// <returns>The line, or why the invoice is left out.</returns>
    public static async Task<(InvoiceBatchLine Line, string Problem)> CheckAsync(IServiceProvider services, InvoiceBatchAction action, Invoice invoice)
    {
        var recipients = action == InvoiceBatchAction.Issue
            ? null
            : InvoiceCallText.Recipients(invoice.BillTo);

        if (action == InvoiceBatchAction.Remind)
        {
            if (invoice.Status != InvoiceStatus.Open || invoice.AmountDue <= 0m)
            {
                return (null, "it owes nothing now");
            }
        }
        else
        {
            if (invoice.Status != InvoiceStatus.Draft)
            {
                return (null, invoice.Status == InvoiceStatus.PendingApproval ? "it waits for approval" : "it is not a draft");
            }

            switch (InvoiceActionRules.ForIssue(invoice))
            {
                case InvoiceActionProblem.ChargesWhenIssued:
                    return (null, "issuing it charges the customer's saved payment method, so it is issued from its page");
                case InvoiceActionProblem.RevisesAnother:
                    return (null, "issuing it voids the invoice it revises, so it is issued from its page");
            }

            if (InvoiceApprovalRules.Requires(invoice, await services.GetRequiredService<ISiteService>().GetSettingsAsync<InvoicingSettings>()))
            {
                return (null, "its total needs approval: submit it with issueInvoice and submitForApproval");
            }
        }

        if (action != InvoiceBatchAction.Issue && recipients is null)
        {
            return (null, "its customer has no e-mail address");
        }

        var amount = action == InvoiceBatchAction.Remind
            ? invoice.AmountDue
            : invoice.Totals?.Total ?? 0m;

        // A reminder says what is due and to whom; an issued invoice is everything the draft says.
        var fingerprint = action == InvoiceBatchAction.Remind
            ? AIActionPreviews.Fingerprint(new { invoice.AmountDue, invoice.Currency, recipients })
            : AIActionPreviews.Fingerprint(new { invoice.Currency, invoice.BillTo, invoice.Lines, invoice.Totals, invoice.IssueDate, invoice.DueDate, invoice.PaymentTermId, invoice.Schedule });

        return (new InvoiceBatchLine(invoice.ItemId, invoice.Number, InvoiceCallText.Customer(invoice.BillTo), recipients, amount, invoice.Currency, fingerprint), null);
    }

    /// <summary>
    /// Uses up the token of a prepared list and acts on each of its invoices.
    /// </summary>
    /// <param name="services">The services of the tool call.</param>
    /// <param name="token">The token the model gave.</param>
    /// <param name="toolName">The tool that acts, which only takes the lists prepared for it.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>What to tell the model.</returns>
    public static async Task<string> RunAsync(IServiceProvider services, string token, string toolName, CancellationToken cancellationToken)
    {
        var isReminder = toolName == SendInvoiceReminderTool.ToolName;
        var refused = isReminder
            ? "Nothing was sent"
            : "Nothing was issued";

        // Checked before the token is used up, so that a list given to the wrong tool can still be used.
        if (await AIActionPreviews.ReadPreparedAsync<InvoiceBatch>(services, Purpose, token, cancellationToken) is { } shown &&
            shown.Action == InvoiceBatchAction.Remind != isReminder)
        {
            return $"{refused}: this list was prepared for {(isReminder ? IssueInvoiceTool.TheName : SendInvoiceReminderTool.ToolName)}.";
        }

        var (batch, problem) = await AIActionPreviews.TakePreparedAsync<InvoiceBatch>(services, Purpose, token, refused, PrepareInvoiceBatchTool.TheName, cancellationToken);

        if (batch is null)
        {
            return problem;
        }

        var done = new List<object>();
        var leftOut = new List<object>();
        var notEmailed = 0;

        foreach (var line in batch.Lines)
        {
            var (result, left) = await ActAsync(services, batch, line, cancellationToken);

            if (result is not null)
            {
                done.Add(result);
            }

            if (left is not null)
            {
                leftOut.Add(new { invoice = line.Number ?? line.InvoiceId, customer = line.Customer, why = left });
            }

            if (result is not null && left is not null)
            {
                notEmailed++;
            }
        }

        var what = batch.Action switch
        {
            InvoiceBatchAction.Remind => "reminders were e-mailed",
            InvoiceBatchAction.Issue => "draft invoices were issued",
            _ when notEmailed > 0 => $"draft invoices were issued, {done.Count - notEmailed} of them e-mailed",
            _ => "draft invoices were issued and e-mailed",
        };

        return JsonSerializer.Serialize(new
        {
            asked = batch.Lines.Count,
            done = done.Count,
            results = done,
            leftOut,
            message = leftOut.Count == 0
                ? $"All {done.Count} {what}."
                : $"{done.Count} of {batch.Lines.Count} {what}. Tell the user which ones are in leftOut and why. {(notEmailed > 0 ? "An issued invoice that was not e-mailed is no draft any more: it is e-mailed from its page once the reason is fixed." : $"Ask again with {PrepareInvoiceBatchTool.TheName} for those that should still go.")}",
        }, JsonSerializerOptions.Web);
    }

    // Each invoice is a unit of work of its own: one that is refused discards only its own work.
    private static async Task<(object Result, string LeftOut)> ActAsync(IServiceProvider services, InvoiceBatch batch, InvoiceBatchLine line, CancellationToken cancellationToken)
    {
        try
        {
            return await UnitOfWork.RunAsync(services, async scoped =>
            {
                if (await scoped.GetRequiredService<IInvoiceManager>().FindByIdAsync(line.InvoiceId, cancellationToken) is not { } invoice)
                {
                    return (null, "it was deleted");
                }

                var (now, problem) = await CheckAsync(scoped, batch.Action, invoice);

                if (now is null)
                {
                    return (null, problem);
                }

                if (now.Fingerprint != line.Fingerprint)
                {
                    return (null, "it changed since the list was shown");
                }

                if (batch.Action == InvoiceBatchAction.Remind && !batch.SendAnyway &&
                    await ReminderHolds.FindAsync(scoped, invoice, cancellationToken) is { } hold)
                {
                    return (null, hold);
                }

                return batch.Action == InvoiceBatchAction.Remind
                    ? await RemindAsync(scoped, line, cancellationToken)
                    : await IssueAsync(scoped, batch.Action, line, cancellationToken);
            });
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            services.GetService<ILoggerFactory>()?.CreateLogger(typeof(InvoiceBatches)).LogError(exception, "An AI tool could not finish with invoice '{InvoiceId}' of a prepared list.", line.InvoiceId);

            return (null, "it stopped with an error, so look at its page to see whether it was done");
        }
    }

    private static async Task<(object Result, string LeftOut)> RemindAsync(IServiceProvider services, InvoiceBatchLine line, CancellationToken cancellationToken)
    {
        var sent = await services.GetRequiredService<IInvoiceSender>().SendAsync(new InvoiceSendRequest { InvoiceId = line.InvoiceId, IsReminder = true }, cancellationToken);

        return sent.Succeeded
            ? (new { invoice = line.Number, customer = line.Customer, sentTo = line.Recipients, amountDue = line.Amount, currency = line.Currency }, null)
            : (null, string.Join(" ", sent.Errors));
    }

    private static async Task<(object Result, string LeftOut)> IssueAsync(IServiceProvider services, InvoiceBatchAction action, InvoiceBatchLine line, CancellationToken cancellationToken)
    {
        var issued = await services.GetRequiredService<IInvoiceCommandService>().IssueAsync(line.InvoiceId, cancellationToken);

        if (issued.NeedsApproval)
        {
            return (null, "worked out again for issuing, its total needs approval");
        }

        if (!issued.Succeeded)
        {
            return (null, string.Join(" ", issued.Errors));
        }

        var invoice = issued.Invoice;
        string problem = null;

        if (action == InvoiceBatchAction.IssueAndSend)
        {
            var sent = await services.GetRequiredService<IInvoiceSender>().SendAsync(new InvoiceSendRequest { InvoiceId = line.InvoiceId }, cancellationToken);

            problem = sent.Succeeded
                ? null
                : $"it was issued as {invoice.Number}, but not e-mailed: {string.Join(" ", sent.Errors)}";
        }

        return (new
        {
            invoice = invoice.Number,
            id = invoice.ItemId,
            customer = line.Customer,
            total = invoice.Totals?.Total ?? 0m,
            currency = invoice.Currency,
            sentTo = problem is null ? line.Recipients : null,
        }, problem);
    }
}
