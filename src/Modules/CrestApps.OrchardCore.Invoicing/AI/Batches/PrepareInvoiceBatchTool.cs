using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Invoicing.AI.Batches;

/// <summary>
/// Prepares an exact list of invoices to remind of or to issue, so that a person is asked about all of them once. It changes
/// nothing: <see cref="SendInvoiceReminderTool"/> and <see cref="IssueInvoiceTool"/> act on the list with the token it gives.
/// </summary>
internal sealed class PrepareInvoiceBatchTool : InvoiceAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "prepareInvoiceBatch";

    private static readonly JsonElement _schema = Schema($$"""
        {
          "type": "object",
          "properties": {
            "action": { "type": "string", "enum": ["remind", "issue", "issueAndSend"], "description": "remind: e-mail each customer a reminder of what is still due. issue: issue each draft. issueAndSend: issue each draft and e-mail it to its customer." },
            "invoices": { "type": "array", "items": { "type": "string" }, "maxItems": {{InvoiceBatches.MaxLines}}, "description": "The numbers or ids of the invoices. Leave it out for every overdue invoice (remind) or every draft (issue)." },
            "page": { "type": "integer", "description": "Without invoices: which {{InvoiceBatches.MaxLines}} of them, 1 when not given." }
          },
          "required": ["action"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Prepares an exact list of invoices to remind customers of, or of drafts to issue, and changes nothing. Use it whenever there is more than one: the user is then asked once for the whole list. It returns each invoice with its customer, addresses and amount, the totals, those left out and why, and a previewToken. Show the list, then call sendInvoiceReminder (remind) or issueInvoice (issue, issueAndSend) with only that previewToken.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        InvoiceBatchAction? action = Read(arguments, "action")?.ToUpperInvariant() switch
        {
            "REMIND" => InvoiceBatchAction.Remind,
            "ISSUE" => InvoiceBatchAction.Issue,
            "ISSUEANDSEND" => InvoiceBatchAction.IssueAndSend,
            _ => null,
        };

        if (action is null)
        {
            return "Nothing was prepared: action must be remind, issue or issueAndSend.";
        }

        if (!AIModuleTools.TryReadStrings(arguments, "invoices", out var keys))
        {
            return "Nothing was prepared: invoices must be a list of invoice numbers or ids.";
        }

        if (!AIModuleTools.TryReadInt(arguments, "page", out var page) || page is < 1)
        {
            return "Nothing was prepared: page must be 1 or more.";
        }

        if (keys is { Count: > InvoiceBatches.MaxLines })
        {
            return $"Nothing was prepared: a list has at most {InvoiceBatches.MaxLines} invoices. Prepare the rest as another list.";
        }

        var leftOut = new List<object>();
        var (invoices, total) = keys is { Count: > 0 }
            ? await FindAsync(services, keys, leftOut, cancellationToken)
            : await ListAsync(services, action.Value, page ?? 1, cancellationToken);
        var lines = new List<InvoiceBatchLine>();

        foreach (var invoice in invoices)
        {
            // Somebody paused the reminders of this customer's invoice, so it only gets one when it is asked for by name.
            var (line, problem) = keys is not { Count: > 0 } && action == InvoiceBatchAction.Remind && invoice.RemindersPaused
                ? (null, "its reminders are paused; name it to send one anyway")
                : await InvoiceBatches.CheckAsync(services, action.Value, invoice);

            if (line is not null)
            {
                lines.Add(line);
            }
            else
            {
                leftOut.Add(new { invoice = invoice.Number ?? invoice.ItemId, customer = invoice.BillTo?.Contact?.Name, why = problem });
            }
        }

        if (lines.Count == 0)
        {
            return Json(new { count = 0, leftOut, message = "Nothing was prepared: no invoice can be on the list." });
        }

        var (token, expiresAt) = await AIActionPreviews.PrepareAsync(services, InvoiceBatches.Purpose, new InvoiceBatch(action.Value, lines), cancellationToken);

        if (token is null)
        {
            return "Nothing was prepared: the site can't keep lists right now. Do it on the invoices' pages.";
        }

        var actingTool = action == InvoiceBatchAction.Remind
            ? SendInvoiceReminderTool.ToolName
            : IssueInvoiceTool.TheName;
        var more = total - ((page ?? 1) * InvoiceBatches.MaxLines);

        return Json(new
        {
            count = lines.Count,
            totals = lines.GroupBy(line => line.Currency).Select(group => new { currency = group.Key, total = group.Sum(line => line.Amount) }),
            invoices = lines.Select(line => new { invoice = line.Number ?? line.InvoiceId, customer = line.Customer, sendTo = line.Recipients, amount = line.Amount, currency = line.Currency }),
            leftOut,
            more = keys is { Count: > 0 } || more <= 0 ? (int?)null : more,
            previewToken = token,
            expiresAt,
            message = $"Nothing has happened yet. Show the user the list and the totals, then call {actingTool} with only this previewToken: it does all {lines.Count} after one question."
                + (keys is { Count: > 0 } || more <= 0 || action == InvoiceBatchAction.Remind ? null : " Prepare the next pages before this list is issued: issued invoices are drafts no more, so the pages move up."),
        });
    }

    private static async Task<(List<Invoice> Invoices, int Total)> FindAsync(IServiceProvider services, IReadOnlyList<string> keys, List<object> leftOut, CancellationToken cancellationToken)
    {
        var found = new List<Invoice>();

        foreach (var key in keys)
        {
            var (invoice, _) = await FindInvoiceAsync(services, key, cancellationToken);

            if (invoice is null)
            {
                leftOut.Add(new { invoice = key, customer = (string)null, why = "no invoice has that number or id" });
            }
            else if (!found.Exists(other => other.ItemId == invoice.ItemId))
            {
                found.Add(invoice);
            }
        }

        return (found, found.Count);
    }

    private static async Task<(List<Invoice> Invoices, int Total)> ListAsync(IServiceProvider services, InvoiceBatchAction action, int page, CancellationToken cancellationToken)
    {
        var query = action == InvoiceBatchAction.Remind
            ? new InvoiceQuery { Status = InvoiceStatus.Open, OverdueOn = await TodayAsync(services) }
            : new InvoiceQuery { Status = InvoiceStatus.Draft };
        var result = await services.GetRequiredService<IInvoiceManager>().PageAsync(page, InvoiceBatches.MaxLines, query, cancellationToken);

        return ([.. result.Entries], result.Count);
    }
}
