using System.Linq.Expressions;
using CrestApps.OrchardCore.Rates.Core.Indexes;
using CrestApps.OrchardCore.Rates.Models;
using CrestApps.OrchardCore.Reports.DataSources;
using CrestApps.OrchardCore.Reports.Designer.DataSources;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using OrchardCore.DataSources;
using OrchardCore.Localization;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Rates.Reports;

/// <summary>
/// A data set of the Rates data source.
/// </summary>
public interface IRatesReportDataSet : IRecordDataSet
{
}

/// <summary>
/// The Rates data source, for reports and data pipelines: the rate card register and the work roles. It holds bill rates
/// only: the cost of people's hours is never in it, so it needs <see cref="RatesPermissions.ViewBillRates"/> and nothing
/// more.
/// </summary>
public sealed class RatesReportDataSource : RecordDataSource, IDataSource
{
    private readonly IRatesReportDataSet[] _dataSets;

    /// <summary>
    /// Initializes a new instance of the <see cref="RatesReportDataSource"/> class.
    /// </summary>
    /// <param name="dataSets">The data sets.</param>
    public RatesReportDataSource(IEnumerable<IRatesReportDataSet> dataSets)
    {
        _dataSets = dataSets.ToArray();
    }

    /// <summary>
    /// Gets the name of the data source.
    /// </summary>
    public static string Name => "Rates";

    /// <summary>
    /// Gets the name people see.
    /// </summary>
    public static LocalizationSource DisplayName { get; } = LocalizationSource.Create<RatesReportDataSource>("Rates");

    /// <summary>
    /// Gets what the data source holds.
    /// </summary>
    public static LocalizationSource Description { get; } = LocalizationSource.Create<RatesReportDataSource>("The rate cards with their bill rates by work role and stage, and the work roles. It holds no cost of anyone's hour.");

    /// <inheritdoc/>
    protected override IEnumerable<IRecordDataSet> DataSets => _dataSets;
}

/// <summary>
/// One row per rate of a rate card, and one for its default rate: the card, its scope, currency, dates and status, and
/// the role, stage, kind and value of the rate.
/// </summary>
public sealed class RateCardRegisterDataSet : IndexedReportDataSet<RateCard, RateCardIndex, RateCardRegisterRow>, IRatesReportDataSet
{
    /// <summary>
    /// The name of the data set.
    /// </summary>
    public const string DataSetName = "RateCardRegister";

    /// <summary>
    /// The field of the card's id.
    /// </summary>
    public const string RateCardIdField = "RateCardId";

    /// <summary>
    /// The kind of the row of a card's default rate.
    /// </summary>
    public const string DefaultRateKind = "Default";

    /// <summary>
    /// Initializes a new instance of the <see cref="RateCardRegisterDataSet"/> class.
    /// </summary>
    public RateCardRegisterDataSet(
        ISession session,
        IAuthorizationService authorizationService,
        IStringLocalizer<RateCardRegisterDataSet> stringLocalizer)
        : base(
            new DataSetDescriptor(
                DataSetName,
                stringLocalizer["Rate card register"],
                stringLocalizer["One row per rate of each rate card, and one for its default rate: the card's scope, currency, dates and status, and the work role, stage, kind and value of the rate. Bill rates only."]),
            session,
            authorizationService,
            RatesConstants.CollectionName,
            RatesPermissions.ViewBillRates)
    {
        var S = stringLocalizer;
        var card = S["Rate card"].Value;
        var rate = S["Rate"].Value;

        AddField(RateCardIdField, S["Rate card ID"], DataFieldType.Text, row => row.Card.ItemId, card).Identifier();
        AddField("RateCardName", S["Rate card"], DataFieldType.Text, row => row.Card.Name, card);
        AddField(nameof(RateCard.ScopeKind), S["Scope kind"], DataFieldType.Text, row => row.Card.ScopeKind, card);
        AddField(nameof(RateCard.Scope), S["Scope"], DataFieldType.Text, row => row.Card.Scope.ToString(), card).Description = S["The record the card applies to, as Kind:Id; empty for the default card."].Value;
        AddField(nameof(RateCard.Currency), S["Currency"], DataFieldType.Text, row => row.Card.Currency, card);
        AddField(nameof(RateCard.Status), S["Status"], DataFieldType.Text, row => row.Card.Status.ToString(), card);
        AddField(nameof(RateCard.EffectiveFrom), S["First day"], DataFieldType.Date, row => row.Card.EffectiveFrom.ToDateTime(TimeOnly.MinValue), card);
        AddField(nameof(RateCard.EffectiveTo), S["Last day"], DataFieldType.Date, row => row.Card.EffectiveTo?.ToDateTime(TimeOnly.MinValue), card);

        AddField(nameof(RateLine.WorkRoleId), S["Work role ID"], DataFieldType.Text, row => row.Line?.WorkRoleId, rate)
            .Identifier(new DataFieldReference(RatesReportDataSource.Name, WorkRolesDataSet.DataSetName, WorkRolesDataSet.WorkRoleIdField));
        AddField(nameof(RateLine.TimeStageId), S["Stage ID"], DataFieldType.Text, row => row.Line?.TimeStageId, rate);
        AddField(nameof(RateLine.Kind), S["Kind"], DataFieldType.Text, row => row.Line?.Kind.ToString() ?? DefaultRateKind, rate).Description = S["Fixed for an hourly amount, Multiplier for a factor of the role's rate, Default for the card's default rate."].Value;
        AddField(nameof(RateLine.Value), S["Value"], DataFieldType.Decimal, row => row.Line?.Value ?? row.Card.DefaultRate, rate).Description = S["The hourly amount in the card's currency, or the factor of a multiplier."].Value;

        CompleteDescription();
    }

    /// <inheritdoc/>
    protected override IReadOnlyDictionary<string, Expression<Func<RateCardIndex, string>>> KeyColumns =>
        new Dictionary<string, Expression<Func<RateCardIndex, string>>>(StringComparer.Ordinal)
        {
            [RateCardIdField] = index => index.ItemId,
        };

    /// <inheritdoc/>
    protected override void DescribeColumns(ReportIndexConditions<RateCardIndex> columns)
    {
        columns.Text("RateCardName", nameof(RateCardIndex.Name));
        columns.Text(nameof(RateCard.Currency), nameof(RateCardIndex.Currency));
        columns.Text(nameof(RateCard.Status), nameof(RateCardIndex.Status));
        columns.Text(nameof(RateCard.ScopeKind), nameof(RateCardIndex.ScopeKind));
    }

    /// <inheritdoc/>
    protected override IEnumerable<RateCardRegisterRow> GetRows(RateCard document)
    {
        if (document.DefaultRate is not null)
        {
            yield return new RateCardRegisterRow(document, null);
        }

        foreach (var line in document.Lines ?? [])
        {
            yield return new RateCardRegisterRow(document, line);
        }
    }
}

/// <summary>
/// A row of the rate card register.
/// </summary>
/// <param name="Card">The card.</param>
/// <param name="Line">The rate, or <see langword="null"/> for the card's default rate.</param>
public sealed record RateCardRegisterRow(RateCard Card, RateLine Line);

/// <summary>
/// One row per work role.
/// </summary>
public sealed class WorkRolesDataSet : IndexedReportDataSet<WorkRole, WorkRoleIndex>, IRatesReportDataSet
{
    /// <summary>
    /// The name of the data set.
    /// </summary>
    public const string DataSetName = "WorkRoles";

    /// <summary>
    /// The field of the role's id.
    /// </summary>
    public const string WorkRoleIdField = "WorkRoleId";

    /// <summary>
    /// Initializes a new instance of the <see cref="WorkRolesDataSet"/> class.
    /// </summary>
    public WorkRolesDataSet(
        ISession session,
        IAuthorizationService authorizationService,
        IStringLocalizer<WorkRolesDataSet> stringLocalizer)
        : base(
            new DataSetDescriptor(DataSetName, stringLocalizer["Work roles"], stringLocalizer["One row per work role: its code, name and whether it is in use."]),
            session,
            authorizationService,
            RatesConstants.CollectionName,
            RatesPermissions.ViewBillRates)
    {
        var S = stringLocalizer;
        var role = S["Work role"].Value;

        AddField(WorkRoleIdField, S["Work role ID"], DataFieldType.Text, row => row.ItemId, role).Identifier();
        AddField(nameof(WorkRole.Code), S["Code"], DataFieldType.Text, row => row.Code, role);
        AddField(nameof(WorkRole.Name), S["Name"], DataFieldType.Text, row => row.Name, role);
        AddField(nameof(WorkRole.Active), S["In use"], DataFieldType.Boolean, row => row.Active, role);

        CompleteDescription();
    }

    /// <inheritdoc/>
    protected override IReadOnlyDictionary<string, Expression<Func<WorkRoleIndex, string>>> KeyColumns =>
        new Dictionary<string, Expression<Func<WorkRoleIndex, string>>>(StringComparer.Ordinal)
        {
            [WorkRoleIdField] = index => index.ItemId,
        };

    /// <inheritdoc/>
    protected override void DescribeColumns(ReportIndexConditions<WorkRoleIndex> columns)
    {
        columns.Text(nameof(WorkRole.Code), nameof(WorkRoleIndex.Code));
        columns.Text(nameof(WorkRole.Name), nameof(WorkRoleIndex.Name));
    }
}
