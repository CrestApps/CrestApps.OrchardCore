using System.Linq.Expressions;
using CrestApps.OrchardCore.Invoicing.Core;
using CrestApps.OrchardCore.Invoicing.Core.Indexes;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Reports;
using CrestApps.OrchardCore.Reports.DataSources;
using CrestApps.OrchardCore.Reports.Designer.DataSources;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.DataSources;
using OrchardCore.Modules;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Invoicing.Billing;

/// <summary>
/// One row per billable item of billing review (plan M17): its state, customer, source, agreement, project, subject,
/// day, quantity, price and amount, and how often reviewers adjusted it. It is all money, so it needs the Review billing
/// permission; readers without it get no rows.
/// </summary>
public sealed class BillingReviewItemsReportDataSet : IndexedReportDataSet<BillableItem, BillableItemReviewIndex>, IInvoicingReportDataSet
{
    /// <summary>
    /// The name of the data set.
    /// </summary>
    public const string DataSetName = "BillingReviewItems";

    private const string ItemIdField = "ItemId";
    private const string CreatedField = "CreatedUtc";

    /// <summary>
    /// Initializes a new instance of the <see cref="BillingReviewItemsReportDataSet"/> class.
    /// </summary>
    public BillingReviewItemsReportDataSet(ISession session, IAuthorizationService authorizationService, IStringLocalizer<BillingReviewItemsReportDataSet> stringLocalizer)
        : base(
            new DataSetDescriptor(DataSetName, stringLocalizer["Billing review items"], stringLocalizer["One row per billable item: its review state, customer, source, agreement, project and subject, its day, quantity, price and amount, and how often it was adjusted."]),
            session,
            authorizationService,
            InvoicingConstants.CollectionName,
            InvoicingPermissions.ReviewBilling)
    {
        var S = stringLocalizer;
        var item = S["Item"].Value;
        var money = S["Money"].Value;
        var inCurrency = S["In the item's currency."].Value;

        AddField(ItemIdField, S["Item ID"], DataFieldType.Text, row => row.ItemId, item).Identifier();
        AddField("ReviewState", S["Review state"], DataFieldType.Text, row => row.EffectiveReviewState.ToString(), item);
        AddField(nameof(BillableItem.Kind), S["Kind"], DataFieldType.Text, row => row.Kind.ToString(), item);
        AddField(nameof(BillableItem.Description), S["Description"], DataFieldType.Text, row => row.Description, item);
        AddField("PartyKind", S["Customer kind"], DataFieldType.Text, row => row.Party.IsEmpty ? null : row.Party.Kind, item);
        AddField("PartyId", S["Customer ID"], DataFieldType.Text, row => row.Party.IsEmpty ? null : row.Party.Id, item).Identifier();
        AddField(nameof(BillableItem.PartyName), S["Customer"], DataFieldType.Text, row => row.PartyName, item);
        AddField(nameof(BillableItem.SourceType), S["Source"], DataFieldType.Text, row => row.SourceType, item);
        AddField(nameof(BillableItem.SourceId), S["Source ID"], DataFieldType.Text, row => row.SourceId, item).Identifier();
        AddField(nameof(BillableItem.AgreementId), S["Agreement ID"], DataFieldType.Text, row => row.AgreementId, item).Identifier();
        AddField(nameof(BillableItem.ProjectId), S["Project ID"], DataFieldType.Text, row => row.ProjectId, item).Identifier();
        AddField("Subject", S["Subject"], DataFieldType.Text, row => row.Subject.IsEmpty ? null : row.Subject.ToString(), item);
        AddField(nameof(BillableItem.Date), S["Day"], DataFieldType.Date, row => row.Date.ToDateTime(TimeOnly.MinValue), item);
        AddField(nameof(BillableItem.InvoiceId), S["Invoice ID"], DataFieldType.Text, row => row.InvoiceId, item).Identifier();
        AddField("Adjustments", S["Adjustments"], DataFieldType.Integer, row => (long)(row.Adjustments?.Count(adjustment => adjustment.Action == BillableReviewActions.Adjust) ?? 0), item);
        AddField(CreatedField, S["Created"], DataFieldType.DateTime, row => row.CreatedUtc, item);

        AddField(nameof(BillableItem.Currency), S["Currency"], DataFieldType.Text, row => row.Currency, money);
        AddField(nameof(BillableItem.Quantity), S["Quantity"], DataFieldType.Decimal, row => row.Quantity, money);
        AddField(nameof(BillableItem.UnitPrice), S["Price of each"], DataFieldType.Decimal, row => row.UnitPrice, money).Description = inCurrency;
        AddField(nameof(BillableItem.Amount), S["Amount"], DataFieldType.Decimal, row => row.Amount, money).Description = inCurrency;

        CompleteDescription();
    }

    /// <inheritdoc/>
    protected override (string Field, Expression<Func<BillableItemReviewIndex, DateTime>> Column)? DateColumn
        => (CreatedField, index => index.CreatedUtc);

    /// <inheritdoc/>
    protected override IReadOnlyDictionary<string, Expression<Func<BillableItemReviewIndex, string>>> KeyColumns =>
        new Dictionary<string, Expression<Func<BillableItemReviewIndex, string>>>(StringComparer.Ordinal)
        {
            [ItemIdField] = index => index.ItemId,
            [nameof(BillableItem.AgreementId)] = index => index.AgreementId,
            [nameof(BillableItem.ProjectId)] = index => index.ProjectId,
            ["PartyId"] = index => index.PartyId,
        };

    /// <inheritdoc/>
    protected override void DescribeColumns(ReportIndexConditions<BillableItemReviewIndex> columns)
    {
        columns
            .Text("ReviewState", nameof(BillableItemReviewIndex.ReviewState))
            .Text(nameof(BillableItem.Currency), nameof(BillableItemReviewIndex.Currency))
            .Text(nameof(BillableItem.SourceType), nameof(BillableItemReviewIndex.SourceType));
    }
}

/// <summary>
/// Adds the billing review items to the invoicing data source, for reports and data pipelines.
/// </summary>
[Feature(InvoicingConstants.Features.Billing)]
[RequireFeatures(OrchardCoreFeatureIds.DataPipelinesCore)]
public sealed class BillingReviewDataSourcesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IInvoicingReportDataSet, BillingReviewItemsReportDataSet>();
    }
}
