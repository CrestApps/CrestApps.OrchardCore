using System.Linq.Expressions;
using System.Runtime.CompilerServices;
using CrestApps.OrchardCore.Agreements.Core.Indexes;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Reports.DataSources;
using CrestApps.OrchardCore.Reports.Designer.DataSources;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using OrchardCore.DataSources;
using OrchardCore.Modules;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Agreements.Reports;

/// <summary>
/// One row per recurring line of each agreement, with its price and cost, for users who may see agreement money
/// (<see cref="AgreementsPermissions.ViewAgreementFinancials"/>) of the accounts they may see: recurring revenue by
/// agreement, kind and type. A line whose quantity comes from a source (devices, contacts) has the quantity its source
/// gives today, the quantity the next billing would read.
/// </summary>
public sealed class AgreementRecurringLinesDataSet : IndexedReportDataSet<Agreement, AgreementIndex, AgreementRecurringLineRow>, IAgreementsReportDataSet
{
    /// <summary>
    /// The data set's name.
    /// </summary>
    public const string DataSetName = "AgreementRecurringLines";

    private readonly IAgreementAccessService _access;
    private readonly IEnumerable<IAdditionQuantitySource> _quantitySources;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="AgreementRecurringLinesDataSet"/> class.
    /// </summary>
    public AgreementRecurringLinesDataSet(
        ISession session,
        IAuthorizationService authorizationService,
        IAgreementAccessService access,
        IEnumerable<IAdditionQuantitySource> quantitySources,
        IClock clock,
        IStringLocalizer<AgreementRecurringLinesDataSet> stringLocalizer)
        : base(
            new DataSetDescriptor(DataSetName, stringLocalizer["Agreement recurring lines"], stringLocalizer["One row per recurring line of each agreement: its quantity, price and cost per period, and how often it is billed."]),
            session,
            authorizationService,
            AgreementsConstants.CollectionName,
            AgreementsPermissions.ViewAgreementFinancials,
            AgreementsPermissions.ViewAccountAgreements)
    {
        _access = access;
        _quantitySources = quantitySources;
        _clock = clock;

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
        AddField("CurrentQuantity", S["Quantity today"], DataFieldType.Decimal, row => row.CurrentQuantity, line).Description = S["The fixed quantity, or what the quantity source gives today; empty when the source can't tell."].Value;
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

    /// <inheritdoc/>
    protected override async IAsyncEnumerable<AgreementRecurringLineRow> LoadAsync(DataSourceQuery query, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;

        await foreach (var row in base.LoadAsync(query, cancellationToken))
        {
            // The quantity a billing run reads, read today in the agreement's time zone.
            var quantity = await AgreementAdditionCalculator.ReadQuantityAsync(row.Agreement, row.Line, AgreementPeriods.DayOf(row.Agreement, now), _quantitySources, cancellationToken);

            yield return row with { CurrentQuantity = quantity };
        }
    }
}

/// <summary>
/// A recurring line of an agreement.
/// </summary>
/// <param name="Agreement">The agreement.</param>
/// <param name="Line">The line.</param>
public sealed record AgreementRecurringLineRow(Agreement Agreement, AgreementAddition Line)
{
    /// <summary>
    /// Gets the line's quantity today: its fixed quantity, or what its source gives; <see langword="null"/> when the
    /// source can't tell.
    /// </summary>
    public decimal? CurrentQuantity { get; init; }
}
