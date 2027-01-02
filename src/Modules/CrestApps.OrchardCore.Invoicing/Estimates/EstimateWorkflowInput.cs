using CrestApps.OrchardCore.Core.Deployments;
using System.Globalization;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Rates;
using CrestApps.OrchardCore.Reports.DataSources;
using CrestApps.OrchardCore.Reports.Designer.DataSources;
using Json.Schema;
using Microsoft.Extensions.DependencyInjection;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Invoicing.Estimates;

/// <summary>
/// The input an estimate workflow event starts with: <c>Workflow.Input.EstimateId</c>, <c>Number</c> and so on.
/// </summary>
internal static class EstimateWorkflowInput
{
    public static Dictionary<string, object> ToDictionary(Estimate estimate)
    {
        var party = estimate.BillTo?.Party ?? default;

        return new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["EstimateId"] = estimate.ItemId,
            ["Number"] = estimate.Number,
            ["Status"] = estimate.Status.ToString(),
            ["Currency"] = estimate.Currency,
            ["Total"] = estimate.Totals?.Total ?? 0m,
            ["BillToKind"] = party.IsEmpty ? null : party.Kind,
            ["BillToId"] = party.IsEmpty ? null : party.Id,
            ["BillToName"] = estimate.BillTo?.Contact?.Name,
            ["BillToEmail"] = estimate.BillTo?.Contact?.Email,
            ["ExpiryDate"] = estimate.ExpiryDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["AcceptedBy"] = estimate.GetAcceptanceEvidence()?.SignerName,
            ["DeclineReason"] = estimate.DeclineReason,
            ["InvoiceIds"] = estimate.InvoiceIds.ToArray(),
            ["MonthlyRecurringTotal"] = estimate.MonthlyRecurringTotal,
            ["OpportunityId"] = estimate.OpportunityId,
            ["ApprovalStatus"] = estimate.MarginApproval?.Status.ToString(),
            ["ApprovalNote"] = estimate.MarginApproval?.Note,
            ["Conversions"] = estimate.Conversions.Select(conversion => new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["SectionId"] = conversion.SectionId,
                ["Target"] = conversion.Target,
                ["TargetRef"] = conversion.TargetRef,
                ["Status"] = conversion.Status.ToString(),
            }).ToArray(),
        };
    }
}
