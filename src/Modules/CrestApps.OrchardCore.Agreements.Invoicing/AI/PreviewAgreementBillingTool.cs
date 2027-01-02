using System.Text.Json;
using CrestApps.OrchardCore.Agreements.Invoicing.Services;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Agreements.Invoicing.AI;

/// <summary>
/// Shows what agreements will be invoiced for until a day, less what was billed already, and what isn't billed with why
/// (<see cref="IAgreementBillingForecaster.PreviewAsync"/>). Nothing is billed.
/// </summary>
internal sealed class PreviewAgreementBillingTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "previewAgreementBilling";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "agreementId": { "type": "string", "description": "Only this agreement, by its id from listRecords with kind agreement. Left out, every agreement with something to bill or to say about it, 50 at most." },
        "through": { "type": "string", "description": "The last day to look at, as yyyy-MM-dd; today when left out. Give the last day of the month to see all of the month's billing." }
      },
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Shows what agreements with customers (contracts) will be invoiced for until a day, and bills nothing: each invoice to come with its lines, tax and total, how it is collected and where it is e-mailed, drafts of an earlier billing that are issued too, what isn't billed and why (skipped, problems), credits for days that no longer run, and voided invoices that aren't billed again. What was invoiced already is left out. Hours past an allowance are in it once their period is closed. billAgreements makes the invoices that are due, and needs the previewToken a preview through today returns.";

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
        var today = await AgreementBillingWork.TodayAsync(services);

        if (!AgreementBillingToolResults.TryReadDay(arguments, "through", out var through))
        {
            return "Write through as yyyy-MM-dd.";
        }

        if (through < today || through > today.AddYears(1))
        {
            return $"through is a day from today ({AgreementBillingToolResults.Day(today)}) until a year from now. findInvoices and getInvoice show what was billed before.";
        }

        var agreementId = AIModuleTools.ReadString(arguments, "agreementId");
        var until = through ?? today;
        var (agreements, left, _) = await AgreementBillingDue.ListAsync(services, agreementId, until, cancellationToken);

        if (agreementId is not null && agreements.Count == 0)
        {
            return AgreementBillingToolResults.NotFound;
        }

        var toInvoice = agreements.Where(AgreementBillingDue.HasToInvoice).ToList();
        var (token, expiresAt) = until == today && toInvoice.Count > 0
            ? await AgreementBillingDue.IssueTokenAsync(services, toInvoice, cancellationToken)
            : default;
        var described = new List<object>();

        foreach (var preview in agreements)
        {
            described.Add(await AgreementBillingToolResults.DescribeAsync(services, preview, cancellationToken));
        }

        return AIModuleTools.Json(new
        {
            previewToken = token,
            expiresAt,
            through = AgreementBillingToolResults.Day(until),
            agreements = described,
            totalsToInvoice = toInvoice
                .GroupBy(preview => preview.Currency, StringComparer.OrdinalIgnoreCase)
                .OrderBy(group => group.Key, StringComparer.Ordinal)
                .Select(group => new { currency = group.Key, total = group.Sum(preview => preview.Invoices.Sum(invoice => invoice.Total) + preview.Drafts.Sum(draft => draft.Total)) }),
            agreementsNotShown = left > 0 ? left : (int?)null,
            message = (toInvoice.Count, token) switch
            {
                (0, _) => "Nothing is due to be invoiced until then, and nothing was billed.",
                (_, null) => "Nothing was billed: this is what billing comes to. billAgreements bills only what is due today: preview through today to get its token.",
                _ => $"Nothing was billed: this is what billing comes to. If the user already agreed to exactly this, call {BillAgreementsTool.TheName} now with {(agreementId is null ? "no agreementId" : "the same agreementId")} and this previewToken; otherwise show it to the user and ask.",
            },
            note = AgreementBillingToolResults.UntrustedNote,
        });
    }
}
