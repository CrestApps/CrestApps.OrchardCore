using CrestApps.OrchardCore.AI.Calls;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Invoicing.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Agreements.Invoicing.AI;

/// <summary>
/// Says which agreements are billed and for how much, before a person approves it.
/// </summary>
internal sealed class AgreementBillingCallDescriber : IAIToolCallDescriber
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AgreementBillingCallDescriber"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AgreementBillingCallDescriber(
        IStringLocalizer<AgreementBillingCallDescriber> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async ValueTask<string> DescribeAsync(string toolName, AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        var agreementId = AIModuleTools.ReadString(arguments, "agreementId");
        var (agreements, _, left) = await AgreementBillingDue.ListAsync(arguments.Services, agreementId, await AgreementBillingWork.TodayAsync(arguments.Services), cancellationToken);

        if (agreementId is not null && agreements.Count == 0)
        {
            return S["This will be refused: the agreement was not found."];
        }

        var due = agreements.Where(AgreementBillingDue.HasToInvoice).ToArray();

        if (due.Length == 0)
        {
            return S["Nothing is due that can be billed, so no invoice will be made."];
        }

        var count = due.Sum(agreement => agreement.Invoices.Count + agreement.Drafts.Count);
        var totals = string.Join(", ", due
            .GroupBy(agreement => agreement.Currency)
            .Select(group => AIToolCallText.Money(group.Sum(TotalOf), group.Key)));
        var names = AIToolCallText.Names(due.Select(agreement => string.IsNullOrWhiteSpace(agreement.Name) ? agreement.Number : $"{agreement.Number} ({agreement.Name})"));
        var text = S.Plural(count, "Issue 1 invoice of {1} for the agreements that are due: {2}.", "Issue {0} invoices of {1} in all for the agreements that are due: {2}.", totals, names).Value;
        var charged = due.Any(agreement => agreement.CollectionMode == AgreementCollectionMode.AutoPay)
            ? " " + S["Saved payment methods are charged."].Value
            : null;

        return string.Concat(text, charged, left > 0 ? " " + S["More agreements are due after these."].Value : null);
    }

    private static decimal TotalOf(AgreementBillingPreview agreement)
        => agreement.Invoices.Sum(invoice => invoice.Total) + agreement.Drafts.Sum(draft => draft.Total);
}
