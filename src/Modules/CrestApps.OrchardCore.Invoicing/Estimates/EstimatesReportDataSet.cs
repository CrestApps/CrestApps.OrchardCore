using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Invoicing.Core;
using CrestApps.OrchardCore.Invoicing.Core.Indexes;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Reports;
using CrestApps.OrchardCore.Rates;
using CrestApps.OrchardCore.Reports.DataSources;
using CrestApps.OrchardCore.Reports.Designer.DataSources;
using Json.Schema;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.DataSources;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Invoicing.Estimates;

/// <summary>
/// One row per estimate: its number, status, total, who it is for, and its dates.
/// </summary>
public sealed class EstimatesReportDataSet : IndexedReportDataSet<Estimate, EstimateIndex>, IInvoicingReportDataSet
{
    public EstimatesReportDataSet(ISession session, IAuthorizationService authorizationService, IStringLocalizer<EstimatesReportDataSet> stringLocalizer)
        : base(
            new DataSetDescriptor(
                CommerceReportDataSets.InvoicingSource.Estimates,
                stringLocalizer["Estimates"],
                stringLocalizer["One row per estimate: number, status, total in its currency, who it is for, deposit, and its dates."]),
            session,
            authorizationService,
            InvoicingConstants.CollectionName,
            InvoicingPermissions.ViewEstimates)
    {
        var S = stringLocalizer;
        var estimate = S["Estimate"].Value;
        var money = S["Money"].Value;
        var dates = S["Dates"].Value;

        AddField(CommerceReportDataSets.ItemIdField, S["Estimate ID"], DataFieldType.Text, record => record.ItemId, estimate).Identifier();
        AddField(nameof(Estimate.Number), S["Number"], DataFieldType.Text, record => record.Number, estimate);
        AddField(nameof(Estimate.Status), S["Status"], DataFieldType.Text, record => record.Status, estimate);
        AddField(nameof(Estimate.Revision), S["Revision"], DataFieldType.Integer, record => record.Revision, estimate);
        AddField(nameof(Estimate.Reference), S["Reference"], DataFieldType.Text, record => record.Reference, estimate);
        AddField("BillToId", S["Customer ID"], DataFieldType.Text, record => record.BillTo?.Party is { IsEmpty: false } party ? party.Id : null, estimate).Identifier();
        AddField("BillToName", S["Customer"], DataFieldType.Text, record => record.BillTo?.Contact?.Name, estimate);
        AddField("AcceptedBy", S["Accepted by"], DataFieldType.Text, record => record.GetAcceptanceEvidence()?.SignerName, estimate);
        AddField(nameof(Estimate.OpportunityId), S["Opportunity ID"], DataFieldType.Text, record => record.OpportunityId, estimate).Identifier();
        AddField("Invoiced", S["Invoiced"], DataFieldType.Boolean, record => record.Status == EstimateStatus.Invoiced, estimate);

        AddField(nameof(Estimate.Currency), S["Currency"], DataFieldType.Text, record => record.Currency, money);
        AddField("Total", S["Total"], DataFieldType.Decimal, record => record.Totals?.Total ?? 0m, money);
        AddField("TaxTotal", S["Tax"], DataFieldType.Decimal, record => record.Totals?.TaxTotal ?? 0m, money);
        AddField(nameof(Estimate.MonthlyRecurringTotal), S["Recurring each month"], DataFieldType.Decimal, record => record.MonthlyRecurringTotal, money);
        AddField(nameof(Estimate.DepositPercent), S["Deposit (%)"], DataFieldType.Decimal, record => record.DepositPercent, money);
        AddField(nameof(Estimate.DepositAmount), S["Deposit (amount)"], DataFieldType.Decimal, record => record.DepositAmount, money);

        AddField("IssueDate", S["Date"], DataFieldType.Date, record => record.IssueDate?.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified), dates);
        AddField("ExpiryDate", S["Valid until"], DataFieldType.Date, record => record.ExpiryDate?.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified), dates);
        AddField("CreatedUtc", S["Created"], DataFieldType.DateTime, record => record.CreatedUtc, dates);
        AddField(nameof(Estimate.SentUtc), S["Sent"], DataFieldType.DateTime, record => record.SentUtc, dates);
        AddField(nameof(Estimate.ClosedUtc), S["Answered or expired"], DataFieldType.DateTime, record => record.ClosedUtc, dates);

        CompleteDescription();
    }

    protected override (string Field, System.Linq.Expressions.Expression<Func<EstimateIndex, DateTime>> Column)? DateColumn
        => ("CreatedUtc", index => index.CreatedUtc);
}
