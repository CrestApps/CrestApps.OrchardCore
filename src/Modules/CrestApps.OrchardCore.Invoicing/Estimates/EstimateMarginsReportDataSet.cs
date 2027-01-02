using CrestApps.OrchardCore.Core.Deployments;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Invoicing.Core.Indexes;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Reports;
using CrestApps.OrchardCore.Rates;
using CrestApps.OrchardCore.Reports.DataSources;
using CrestApps.OrchardCore.Reports.Designer.DataSources;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.DataSources;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Invoicing.Estimates;

/// <summary>
/// One row per estimate with its revenue, cost, margin and discount, for people who may see costs
/// (<see cref="RatesPermissions.ViewCostRates"/>): the average margin of quotes, and quotes needing approval.
/// </summary>
public sealed class EstimateMarginsReportDataSet : IndexedReportDataSet<Estimate, EstimateIndex>, IInvoicingReportDataSet
{
    /// <summary>
    /// The data set's name.
    /// </summary>
    public const string DataSetName = "EstimateMargins";

    public EstimateMarginsReportDataSet(ISession session, IAuthorizationService authorizationService, IStringLocalizer<EstimateMarginsReportDataSet> stringLocalizer)
        : base(
            new DataSetDescriptor(
                DataSetName,
                stringLocalizer["Estimate margins"],
                stringLocalizer["One row per estimate: what its lines in the offer bring in and cost, its margin and discount, and its approval. Only for people who may see costs."]),
            session,
            authorizationService,
            InvoicingConstants.CollectionName,
            RatesPermissions.ViewCostRates)
    {
        var S = stringLocalizer;
        var estimate = S["Estimate"].Value;
        var money = S["Money"].Value;

        AddField(CommerceReportDataSets.ItemIdField, S["Estimate ID"], DataFieldType.Text, record => record.ItemId, estimate).Identifier();
        AddField(nameof(Estimate.Number), S["Number"], DataFieldType.Text, record => record.Number, estimate);
        AddField(nameof(Estimate.Status), S["Status"], DataFieldType.Text, record => record.Status, estimate);
        AddField(nameof(Estimate.OpportunityId), S["Opportunity ID"], DataFieldType.Text, record => record.OpportunityId, estimate).Identifier();
        AddField("ApprovalStatus", S["Approval"], DataFieldType.Text, record => record.MarginApproval?.Status.ToString(), estimate);
        AddField(nameof(Estimate.Currency), S["Currency"], DataFieldType.Text, record => record.Currency, money);
        AddField("Revenue", S["Revenue"], DataFieldType.Decimal, record => DefaultEstimateMarginService.Compute(record).Revenue, money);
        AddField("Cost", S["Cost"], DataFieldType.Decimal, record => DefaultEstimateMarginService.Compute(record).Cost, money);
        AddField("Margin", S["Margin"], DataFieldType.Decimal, record => DefaultEstimateMarginService.Compute(record).Margin, money);
        AddField("MarginPercent", S["Margin (%)"], DataFieldType.Decimal, record => DefaultEstimateMarginService.Compute(record).MarginPercent, money);
        AddField("DiscountPercent", S["Discount (%)"], DataFieldType.Decimal, record => DefaultEstimateMarginService.Compute(record).DiscountPercent, money);
        AddField("LinesWithoutCost", S["Lines without a cost"], DataFieldType.Integer, record => DefaultEstimateMarginService.Compute(record).LinesWithoutCost, money);
        AddField(nameof(Estimate.MonthlyRecurringTotal), S["Recurring each month"], DataFieldType.Decimal, record => record.MonthlyRecurringTotal, money);
        AddField("CreatedUtc", S["Created"], DataFieldType.DateTime, record => record.CreatedUtc, S["Dates"].Value);

        CompleteDescription();
    }

    protected override (string Field, System.Linq.Expressions.Expression<Func<EstimateIndex, DateTime>> Column)? DateColumn
        => ("CreatedUtc", index => index.CreatedUtc);
}
