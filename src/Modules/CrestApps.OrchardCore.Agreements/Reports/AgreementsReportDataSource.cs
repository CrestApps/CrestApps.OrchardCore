using System.Linq.Expressions;
using CrestApps.OrchardCore.Agreements.Core.Indexes;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Reports.DataSources;
using CrestApps.OrchardCore.Reports.Designer.DataSources;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using OrchardCore.DataSources;
using OrchardCore.Localization;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Agreements.Reports;

/// <summary>
/// A data set of the Agreements data source.
/// </summary>
public interface IAgreementsReportDataSet : IRecordDataSet
{
}

/// <summary>
/// The Agreements data source for Data Pipelines and the Report Builder: the agreement register, the agreement types,
/// the amendments, the balance of each entitlement and, for users who may see the money of agreements, their recurring
/// lines.
/// </summary>
public sealed class AgreementsReportDataSource : RecordDataSource, IDataSource
{
    private readonly IAgreementsReportDataSet[] _dataSets;

    /// <summary>
    /// Initializes a new instance of the <see cref="AgreementsReportDataSource"/> class.
    /// </summary>
    /// <param name="dataSets">The data sets.</param>
    public AgreementsReportDataSource(IEnumerable<IAgreementsReportDataSet> dataSets)
    {
        _dataSets = dataSets.ToArray();
    }

    /// <summary>
    /// Gets the source's name.
    /// </summary>
    public static string Name => "Agreements";

    /// <summary>
    /// Gets the name people see.
    /// </summary>
    public static LocalizationSource DisplayName { get; } = LocalizationSource.Create<AgreementsReportDataSource>("Agreements");

    /// <summary>
    /// Gets the description.
    /// </summary>
    public static LocalizationSource Description { get; } = LocalizationSource.Create<AgreementsReportDataSource>("Agreements with accounts: their kind, type, dates and status, the agreement types, amendments, the balance of each entitlement, and for users who may see agreement money, their recurring lines.");

    /// <inheritdoc/>
    protected override IEnumerable<IRecordDataSet> DataSets => _dataSets;
}

/// <summary>
/// One row per agreement: its number, name, kind, type, account, dates, when it was cancelled, the agreement it renews
/// and its status. It holds no money.
/// </summary>
public sealed class AgreementRegisterDataSet : IndexedReportDataSet<Agreement, AgreementIndex>, IAgreementsReportDataSet
{
    /// <summary>
    /// The data set's name.
    /// </summary>
    public const string DataSetName = "AgreementRegister";

    /// <summary>
    /// The agreement id field.
    /// </summary>
    public const string AgreementIdField = "AgreementId";

    private readonly IAgreementAccessService _access;

    /// <summary>
    /// Initializes a new instance of the <see cref="AgreementRegisterDataSet"/> class.
    /// </summary>
    public AgreementRegisterDataSet(ISession session, IAuthorizationService authorizationService, IAgreementAccessService access, IStringLocalizer<AgreementRegisterDataSet> stringLocalizer)
        : base(
            new DataSetDescriptor(DataSetName, stringLocalizer["Agreement register"], stringLocalizer["One row per agreement: its number, name, kind, type, account, dates and status."]),
            session,
            authorizationService,
            AgreementsConstants.CollectionName,
            AgreementsPermissions.ViewAccountAgreements)
    {
        _access = access;

        var S = stringLocalizer;
        var group = S["Agreement"].Value;
        var dates = S["Dates"].Value;

        AddField(AgreementIdField, S["Agreement ID"], DataFieldType.Text, record => record.ItemId, group).Identifier();
        AddField(nameof(Agreement.Number), S["Number"], DataFieldType.Text, record => record.Number, group);
        AddField(nameof(Agreement.Name), S["Name"], DataFieldType.Text, record => record.Name, group);
        AddField(nameof(Agreement.Status), S["Status"], DataFieldType.Text, record => record.Status.ToString(), group);
        AddField(nameof(Agreement.Kind), S["Kind"], DataFieldType.Text, record => record.Kind, group);
        AddField(nameof(Agreement.TypeId), S["Type ID"], DataFieldType.Text, record => record.TypeId, group)
            .Identifier(new DataFieldReference(AgreementsReportDataSource.Name, AgreementTypesDataSet.DataSetName, AgreementTypesDataSet.TypeIdField));
        AddField(nameof(Agreement.AccountId), S["Account ID"], DataFieldType.Text, record => record.AccountId, group);
        AddField(nameof(Agreement.Currency), S["Currency"], DataFieldType.Text, record => record.Currency, group);
        AddField("Entitlements", S["Entitlements"], DataFieldType.Integer, record => record.Entitlements?.Count ?? 0, group);
        AddField(nameof(Agreement.StartDate), S["First day"], DataFieldType.Date, record => record.StartDate.ToDateTime(TimeOnly.MinValue), dates);
        AddField(nameof(Agreement.EndDate), S["Last day"], DataFieldType.Date, record => record.EndDate?.ToDateTime(TimeOnly.MinValue), dates);
        AddField(nameof(Agreement.TimeZoneId), S["Time zone"], DataFieldType.Text, record => record.TimeZoneId, dates);
        AddField(nameof(Agreement.CreatedUtc), S["Created"], DataFieldType.DateTime, record => record.CreatedUtc, dates);
        AddField(nameof(Agreement.CanceledUtc), S["Cancelled"], DataFieldType.DateTime, record => record.CanceledUtc, dates);
        AddField(nameof(Agreement.ParentAgreementId), S["Renewal of"], DataFieldType.Text, record => record.ParentAgreementId, group)
            .Identifier(new DataFieldReference(AgreementsReportDataSource.Name, DataSetName, AgreementIdField));

        CompleteDescription();
    }

    /// <inheritdoc/>
    protected override IReadOnlyDictionary<string, Expression<Func<AgreementIndex, string>>> KeyColumns =>
        new Dictionary<string, Expression<Func<AgreementIndex, string>>>(StringComparer.Ordinal)
        {
            [AgreementIdField] = index => index.ItemId,
            [nameof(Agreement.AccountId)] = index => index.AccountId,
            [nameof(Agreement.TypeId)] = index => index.TypeId,
        };

    /// <inheritdoc/>
    protected override void DescribeColumns(ReportIndexConditions<AgreementIndex> columns)
    {
        columns.Text(nameof(Agreement.Number), nameof(AgreementIndex.Number));
        columns.Text(nameof(Agreement.Name), nameof(AgreementIndex.Name));
        columns.Text(nameof(Agreement.Status), nameof(AgreementIndex.Status));
        columns.Text(nameof(Agreement.Kind), nameof(AgreementIndex.Kind));
    }

    // Grouping in the database reads the whole index, and the rows are narrowed to the agreements a person may see.
    /// <inheritdoc/>
    protected override bool CanAggregate => false;

    /// <inheritdoc/>
    protected override Task<Func<IQueryIndex<AgreementIndex>, IQueryIndex<AgreementIndex>>> RestrictAsync(DataSourceContext context, CancellationToken cancellationToken)
        => AgreementReportScope.RestrictAgreementsAsync(_access, context, cancellationToken);
}

/// <summary>
/// One row per agreement type: its name, kind, term and whether it is offered.
/// </summary>
public sealed class AgreementTypesDataSet : IndexedReportDataSet<AgreementType, AgreementTypeIndex>, IAgreementsReportDataSet
{
    /// <summary>
    /// The data set's name.
    /// </summary>
    public const string DataSetName = "AgreementTypes";

    /// <summary>
    /// The type id field.
    /// </summary>
    public const string TypeIdField = "AgreementTypeId";

    /// <summary>
    /// Initializes a new instance of the <see cref="AgreementTypesDataSet"/> class.
    /// </summary>
    public AgreementTypesDataSet(ISession session, IAuthorizationService authorizationService, IStringLocalizer<AgreementTypesDataSet> stringLocalizer)
        : base(
            new DataSetDescriptor(DataSetName, stringLocalizer["Agreement types"], stringLocalizer["One row per agreement type: its name, kind, term and whether it is offered."]),
            session,
            authorizationService,
            AgreementsConstants.CollectionName,
            AgreementsPermissions.ViewAgreements)
    {
        var S = stringLocalizer;
        var group = S["Agreement type"].Value;

        AddField(TypeIdField, S["Agreement type ID"], DataFieldType.Text, record => record.ItemId, group).Identifier();
        AddField(nameof(AgreementType.Name), S["Name"], DataFieldType.Text, record => record.Name, group);
        AddField(nameof(AgreementType.Kind), S["Kind"], DataFieldType.Text, record => record.Kind, group);
        AddField(nameof(AgreementType.TermMonths), S["Term in months"], DataFieldType.Integer, record => record.TermMonths, group);
        AddField(nameof(AgreementType.Currency), S["Currency"], DataFieldType.Text, record => record.Currency, group);
        AddField(nameof(AgreementType.Enabled), S["Offered"], DataFieldType.Boolean, record => record.Enabled, group);

        CompleteDescription();
    }

    /// <inheritdoc/>
    protected override IReadOnlyDictionary<string, Expression<Func<AgreementTypeIndex, string>>> KeyColumns =>
        new Dictionary<string, Expression<Func<AgreementTypeIndex, string>>>(StringComparer.Ordinal)
        {
            [TypeIdField] = index => index.ItemId,
        };

    /// <inheritdoc/>
    protected override void DescribeColumns(ReportIndexConditions<AgreementTypeIndex> columns)
    {
        columns.Text(nameof(AgreementType.Name), nameof(AgreementTypeIndex.Name));
        columns.Text(nameof(AgreementType.Kind), nameof(AgreementTypeIndex.Kind));
    }
}
