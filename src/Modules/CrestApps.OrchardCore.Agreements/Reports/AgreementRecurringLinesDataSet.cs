using System.Linq.Expressions;
using CrestApps.OrchardCore.Agreements.Core.Indexes;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Reports.DataSources;
using CrestApps.OrchardCore.Reports.Designer.DataSources;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using OrchardCore.DataSources;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Agreements.Reports;

/// <summary>
/// One row per recurring line of each agreement, with its price and cost, for users who may see agreement money
/// (<see cref="AgreementsPermissions.ViewAgreementFinancials"/>) of the accounts they may see: recurring revenue by
/// agreement, kind and type.
/// </summary>
public sealed class AgreementRecurringLinesDataSet : IndexedReportDataSet<Agreement, AgreementIndex, AgreementRecurringLineRow>, IAgreementsReportDataSet
{
    /// <summary>
    /// The data set's name.
    /// </summary>
    public const string DataSetName = "AgreementRecurringLines";

    private readonly IAgreementAccessService _access;

    /// <summary>
    /// Initializes a new instance of the <see cref="AgreementRecurringLinesDataSet"/> class.
    /// </summary>
    public AgreementRecurringLinesDataSet(ISession session, IAuthorizationService authorizationService, IAgreementAccessService access, IStringLocalizer<AgreementRecurringLinesDataSet> stringLocalizer)
        : base(
            new DataSetDescriptor(DataSetName, stringLocalizer["Agreement recurring lines"], stringLocalizer["One row per recurring line of each agreement: its quantity, price and cost per period, and how often it is billed."]),
            session,
            authorizationService,
            AgreementsConstants.CollectionName,
            AgreementsPermissions.ViewAgreementFinancials,
            AgreementsPermissions.ViewAccountAgreements)
    {
        _access = access;

        var S = stringLocalizer;
        var agreement = S["Agreement"].Value;
        var line = S["Recurring line"].Value;

        AddField(AgreementRegisterDataSet.AgreementIdField, S["Agreement ID"], DataFieldType.Text, row => row.Agreement.ItemId, agreement)
            .Identifier(new DataFieldReference(AgreementsReportDataSource.Name, AgreementRegisterDataSet.DataSetName, AgreementRegisterDataSet.AgreementIdField));
        AddField("Number", S["Number"], DataFieldType.Text, row => row.Agreement.Number, agreement);
        AddField("Status", S["Status"], DataFieldType.Text, row => row.Agreement.Status.ToString(), agreement);
        AddField("Kind", S["Kind"], DataFieldType.Text, row => row.Agreement.Kind, agreement);
        AddField("TypeId", S["Type ID"], DataFieldType.Text, row => row.Agreement.TypeId, agreement);
        AddField("AccountId", S["Account ID"], DataFieldType.Text, row => row.Agreement.AccountId, agreement);
        AddField("Currency", S["Currency"], DataFieldType.Text, row => row.Agreement.Currency, agreement);
        AddField("LineId", S["Line ID"], DataFieldType.Text, row => row.Line.Id, line);
        AddField("Description", S["Description"], DataFieldType.Text, row => row.Line.Description, line);
        AddField("ProductId", S["Product ID"], DataFieldType.Text, row => row.Line.ProductId, line);
        AddField("Quantity", S["Fixed quantity"], DataFieldType.Decimal, row => row.Line.Quantity, line);
        AddField("QuantitySource", S["Quantity source"], DataFieldType.Text, row => row.Line.QuantitySource, line);
        AddField("UnitPrice", S["Unit price"], DataFieldType.Decimal, row => row.Line.UnitPrice, line);
        AddField("UnitCost", S["Unit cost"], DataFieldType.Decimal, row => row.Line.UnitCost, line);
        AddField("Frequency", S["Billed"], DataFieldType.Text, row => row.Line.Frequency.ToString(), line);
        AddField("Timing", S["Billed at"], DataFieldType.Text, row => row.Line.Timing.ToString(), line);

        CompleteDescription();
    }

    /// <inheritdoc/>
    protected override IReadOnlyDictionary<string, Expression<Func<AgreementIndex, string>>> KeyColumns =>
        new Dictionary<string, Expression<Func<AgreementIndex, string>>>(StringComparer.Ordinal)
        {
            [AgreementRegisterDataSet.AgreementIdField] = index => index.ItemId,
            ["AccountId"] = index => index.AccountId,
        };

    /// <inheritdoc/>
    protected override void DescribeColumns(ReportIndexConditions<AgreementIndex> columns)
    {
        columns.Text("Number", nameof(AgreementIndex.Number));
        columns.Text("Status", nameof(AgreementIndex.Status));
        columns.Text("Kind", nameof(AgreementIndex.Kind));
    }

    /// <inheritdoc/>
    protected override Task<Func<IQueryIndex<AgreementIndex>, IQueryIndex<AgreementIndex>>> RestrictAsync(DataSourceContext context, CancellationToken cancellationToken)
        => AgreementReportScope.RestrictAgreementsAsync(_access, context, cancellationToken);

    /// <inheritdoc/>
    protected override IEnumerable<AgreementRecurringLineRow> GetRows(Agreement document)
        => (document.Additions ?? []).Select(line => new AgreementRecurringLineRow(document, line));
}

/// <summary>
/// A recurring line of an agreement.
/// </summary>
/// <param name="Agreement">The agreement.</param>
/// <param name="Line">The line.</param>
public sealed record AgreementRecurringLineRow(Agreement Agreement, AgreementAddition Line);
