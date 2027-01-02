using System.Text.Json;
using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Invoicing.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using YesSql;
using YesSqlSession = YesSql.ISession;

namespace CrestApps.OrchardCore.Agreements.Invoicing.AI;

/// <summary>
/// Makes the invoices of agreements that are due today, as the Bill what is due now button of an agreement's page does
/// (<see cref="IAgreementBillingService.SyncAsync"/>): one agreement's, or those of every agreement with something due.
/// Each charge is billed once, so calling it again makes nothing new.
/// </summary>
internal sealed class BillAgreementsTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "billAgreements";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "agreementId": { "type": "string", "description": "Only this agreement, by its id from listRecords with kind agreement. Left out, every agreement with something due today or earlier." },
        "previewToken": { "type": "string", "description": "The token previewAgreementBilling returned for today and the same agreement." }
      },
      "required": ["previewToken"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Makes, issues and sends or charges the invoices of agreements (contracts) that are due today or earlier, as each agreement says: one agreement's, or those of all. It can't bill ahead of the day. Call previewAgreementBilling first, show the user what is billed, and pass its previewToken. Each charge is billed once, so calling it again makes nothing new. Returns each invoice, and why an agreement couldn't be billed.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc />
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object>
    {
        ["Strict"] = false,
    };

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        var services = arguments.Services;

        // The billing works in units of work of its own, so it has to find what this message changed before.
        try
        {
            await services.GetRequiredService<YesSqlSession>().SaveChangesAsync(cancellationToken);
        }
        catch (ConcurrencyException)
        {
            return "Nothing was billed: an earlier change in this message conflicted with someone else's and was not saved. Ask again in your next message.";
        }

        var agreementId = AIModuleTools.ReadString(arguments, "agreementId");
        var (agreements, _, left) = await AgreementBillingDue.ListAsync(services, agreementId, await AgreementBillingWork.TodayAsync(services), cancellationToken);

        if (agreementId is not null && agreements.Count == 0)
        {
            return $"Nothing was billed: {AgreementBillingToolResults.NotFound}";
        }

        var due = agreements.Where(AgreementBillingDue.HasToInvoice).ToList();

        if (due.Count > 0 && await AgreementBillingDue.TakeTokenAsync(services, AIModuleTools.ReadString(arguments, "previewToken"), due, cancellationToken) is { } refused)
        {
            return refused;
        }

        var billed = new List<object>();
        var taken = new List<(InvoiceStatus Status, object Description)>();
        var problems = agreements
            .Where(preview => !AgreementBillingDue.HasToInvoice(preview) && preview.Problems.Count > 0 && (agreementId is not null || preview.Status == AgreementStatus.Active))
            .Select(preview => AgreementBillingToolResults.DescribeProblem(preview, preview.Problems))
            .ToList();

        foreach (var preview in due)
        {
            await BillAsync(services, preview, billed, taken, problems, cancellationToken);
        }

        var more = left > 0;
        var (issued, waiting) = (taken.Where(invoice => invoice.Status != InvoiceStatus.PendingApproval).ToList(), taken.Where(invoice => invoice.Status == InvoiceStatus.PendingApproval).ToList());

        return AIModuleTools.Json(new
        {
            invoiceCount = billed.Count,
            invoices = billed,
            draftsIssued = issued.Count > 0 ? issued.Select(invoice => invoice.Description) : null,
            draftsWaitingForApproval = waiting.Count > 0 ? waiting.Select(invoice => invoice.Description) : null,
            problems = problems.Count > 0 ? problems : null,
            moreAgreementsDue = more ? true : (bool?)null,
            message = string.Concat(
                billed.Count switch
                {
                    0 when taken.Count > 0 => "No new invoice was made.",
                    0 => "Nothing was due that could be billed, so no invoice was made.",
                    1 => "1 invoice was made.",
                    _ => $"{billed.Count} invoices were made.",
                },
                issued.Count switch
                {
                    0 => null,
                    1 => " 1 invoice that an earlier billing left as a draft was issued.",
                    _ => $" {issued.Count} invoices that an earlier billing left as drafts were issued.",
                },
                waiting.Count switch
                {
                    0 => null,
                    1 => " 1 invoice that an earlier billing left as a draft was submitted for approval. The customer doesn't have it yet.",
                    _ => $" {waiting.Count} invoices that an earlier billing left as drafts were submitted for approval. The customers don't have them yet.",
                },
                problems.Count > 0 ? " Tell the user about the agreements that have a problem." : null,
                more ? " More agreements have something due: preview again to bill them." : null),
            note = AgreementBillingToolResults.UntrustedNote,
        });
    }

    private static async Task BillAsync(IServiceProvider services, AgreementBillingPreview preview, List<object> billed, List<(InvoiceStatus Status, object Description)> taken, List<object> problems, CancellationToken cancellationToken)
    {
        AgreementBillingResult result;

        try
        {
            result = await services.GetRequiredService<IAgreementBillingService>().SyncAsync(preview.AgreementId, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            services.GetRequiredService<ILogger<BillAgreementsTool>>().LogError(exception, "The billing of the agreement '{AgreementId}' failed.", preview.AgreementId);
            problems.Add(AgreementBillingToolResults.DescribeProblem(preview, ["The billing stopped with an error. Check the agreement's page."]));

            return;
        }

        var invoices = services.GetRequiredService<IInvoiceManager>();

        foreach (var invoiceId in result.InvoiceIds)
        {
            if (await invoices.FindByIdAsync(invoiceId, cancellationToken) is { } invoice)
            {
                billed.Add(AgreementBillingToolResults.DescribeInvoice(services, preview, invoice));
            }
        }

        // One at the approval amount waits for its approver now, so it is told apart from those the customer has.
        foreach (var draft in preview.Drafts.Where(draft => !result.InvoiceIds.Contains(draft.InvoiceId)))
        {
            if (await invoices.FindByIdAsync(draft.InvoiceId, cancellationToken) is { Status: not InvoiceStatus.Draft } invoice)
            {
                taken.Add((invoice.Status, AgreementBillingToolResults.DescribeInvoice(services, preview, invoice)));
            }
        }

        string[] errors = [.. result.Errors, .. string.IsNullOrEmpty(result.Billing?.Problem) ? Array.Empty<string>() : [result.Billing.Problem]];

        if (errors.Length == 0 && result.Billing is null)
        {
            errors = [.. preview.Problems];
        }

        if (errors.Length > 0)
        {
            problems.Add(AgreementBillingToolResults.DescribeProblem(preview, errors));
        }
    }
}
