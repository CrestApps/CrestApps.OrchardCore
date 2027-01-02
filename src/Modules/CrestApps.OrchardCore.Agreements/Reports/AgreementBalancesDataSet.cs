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
using YesSql.Services;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Agreements.Reports;

/// <summary>
/// One row per entitlement of each agreement in force or paused, with its balance in the period that holds today in the
/// agreement's time zone: the allowance, what was carried in, bought and used, what is left, the overage and the share
/// used. Hours, incidents and units are counted, never priced, so it needs only
/// <see cref="AgreementsPermissions.ViewAccountAgreements"/>, and holds the agreements of the accounts its reader may see.
/// </summary>
public sealed class AgreementBalancesDataSet : RecordDataSet<AgreementBalanceRow>, IAgreementsReportDataSet
{
    /// <summary>
    /// The data set's name.
    /// </summary>
    public const string DataSetName = "AgreementBalances";

    private static readonly string[] _inForce = [nameof(AgreementStatus.Active), nameof(AgreementStatus.Paused)];

    private readonly ISession _session;
    private readonly IAuthorizationService _authorizationService;
    private readonly IAgreementBalanceService _balances;
    private readonly IClock _clock;
    private readonly IAgreementAccessService _access;

    /// <summary>
    /// Initializes a new instance of the <see cref="AgreementBalancesDataSet"/> class.
    /// </summary>
    public AgreementBalancesDataSet(
        ISession session,
        IAuthorizationService authorizationService,
        IAgreementBalanceService balances,
        IClock clock,
        IAgreementAccessService access,
        IStringLocalizer<AgreementBalancesDataSet> stringLocalizer)
        : base(new DataSetDescriptor(
            DataSetName,
            stringLocalizer["Agreement balances"],
            stringLocalizer["One row per entitlement of each agreement in force or paused, for the period that holds today: the allowance, carried in, bought, used, left, overage and the share used."]))
    {
        _session = session;
        _authorizationService = authorizationService;
        _balances = balances;
        _clock = clock;
        _access = access;

        var S = stringLocalizer;
        var agreement = S["Agreement"].Value;
        var entitlement = S["Entitlement"].Value;
        var balance = S["Balance"].Value;
        var inUnit = S["In the entitlement's unit: minutes for hours, a count for incidents, the agreement's currency for money."].Value;

        AddField(AgreementRegisterDataSet.AgreementIdField, S["Agreement ID"], DataFieldType.Text, row => row.Agreement.ItemId, agreement)
            .Identifier(new DataFieldReference(AgreementsReportDataSource.Name, AgreementRegisterDataSet.DataSetName, AgreementRegisterDataSet.AgreementIdField));
        AddField(nameof(Agreement.Number), S["Number"], DataFieldType.Text, row => row.Agreement.Number, agreement);
        AddField(nameof(Agreement.Name), S["Name"], DataFieldType.Text, row => row.Agreement.Name, agreement);
        AddField(nameof(Agreement.Status), S["Status"], DataFieldType.Text, row => row.Agreement.Status.ToString(), agreement);
        AddField(nameof(Agreement.AccountId), S["Account ID"], DataFieldType.Text, row => row.Agreement.AccountId, agreement).Identifier();

        AddField("EntitlementId", S["Entitlement ID"], DataFieldType.Text, row => row.Balance.Entitlement?.Id, entitlement).Identifier();
        AddField("EntitlementName", S["Entitlement"], DataFieldType.Text, row => row.Balance.Entitlement?.Name, entitlement);
        AddField("EntitlementKind", S["Kind"], DataFieldType.Text, row => row.Balance.Entitlement?.Kind.ToString(), entitlement).Description = S["Hours, Money, Incidents or Unlimited."].Value;
        AddField("EntitlementPeriod", S["Renews"], DataFieldType.Text, row => row.Balance.Entitlement?.Period.ToString(), entitlement).Description = S["Term, Month, Quarter or Year."].Value;

        AddField("PeriodStart", S["Period first day"], DataFieldType.Date, row => row.Balance.Current?.Start.ToDateTime(TimeOnly.MinValue), balance);
        AddField("PeriodEnd", S["Period last day"], DataFieldType.Date, row => row.Balance.Current?.End?.ToDateTime(TimeOnly.MinValue), balance);
        AddField("Allowance", S["Allowance"], DataFieldType.Decimal, row => row.Balance.Current?.Allowance, balance).Description = inUnit;
        AddField("CarriedIn", S["Carried in"], DataFieldType.Decimal, row => row.Balance.Current?.CarriedIn, balance).Description = inUnit;
        AddField("FromPurchases", S["Used from purchases"], DataFieldType.Decimal, row => row.Balance.Current?.FromPurchases, balance).Description = inUnit;
        AddField("Used", S["Used"], DataFieldType.Decimal, row => row.Balance.Current?.Used, balance).Description = inUnit;
        AddField("Left", S["Left"], DataFieldType.Decimal, row => row.Balance.Current?.Left, balance).Description = inUnit;
        AddField("Overage", S["Overage"], DataFieldType.Decimal, row => row.Balance.Current?.Overage, balance).Description = inUnit;
        AddField("Expired", S["Expired"], DataFieldType.Decimal, row => row.Balance.Current?.Expired, balance).Description = inUnit;
        AddField("UsedPercent", S["Used (%)"], DataFieldType.Decimal, row => row.Balance.Current is { } current ? Math.Round((decimal)current.UsedShare * 100m, 2, MidpointRounding.AwayFromZero) : null, balance);

        Fields.MarkKeyFilterable([AgreementRegisterDataSet.AgreementIdField, nameof(Agreement.AccountId)]);
    }

    /// <inheritdoc/>
    public override async Task<bool> CanReadAsync(DataSourceContext context, CancellationToken cancellationToken = default)
        => context?.User is not null && await _authorizationService.AuthorizeAsync(context.User, AgreementsPermissions.ViewAccountAgreements);

    /// <inheritdoc/>
    protected override async IAsyncEnumerable<AgreementBalanceRow> LoadAsync(DataSourceQuery query, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        ReportRowScope.MarkRestricted(query.Context);

        if (!await CanReadAsync(query.Context, cancellationToken))
        {
            yield break;
        }

        var joinKeys = query.Conditions?.Where(condition => condition is { IsJoinKey: true }).ToArray() ?? [];
        var agreementIds = DataConditions.Keys(joinKeys, AgreementRegisterDataSet.AgreementIdField)?.Select(key => key?.ToString()).ToArray();
        var accountIds = DataConditions.Keys(joinKeys, nameof(Agreement.AccountId))?.Select(key => key?.ToString()).ToArray();

        if (agreementIds is { Length: 0 } || accountIds is { Length: 0 })
        {
            yield break;
        }

        // Only the agreements of the accounts the reader may see, so a stored result of this read is that reader's alone.
        if (await AgreementReportScope.RestrictAgreementsAsync(_access, query.Context, cancellationToken) is not { } scope)
        {
            yield break;
        }

        IQueryIndex<AgreementIndex> Filter(IQueryIndex<AgreementIndex> rows)
        {
            rows = scope(rows).Where(index => index.Status.IsIn(_inForce));

            if (agreementIds is not null)
            {
                rows = rows.Where(index => index.ItemId.IsIn(agreementIds));
            }

            if (accountIds is not null)
            {
                rows = rows.Where(index => index.AccountId.IsIn(accountIds));
            }

            return rows;
        }

        var now = _clock.UtcNow;

        await foreach (var agreement in ReportIndexPages.ReadAsync<Agreement, AgreementIndex>(
            _session,
            Filter,
            (Expression<Func<AgreementIndex, DateTime>>)null,
            AgreementsConstants.CollectionName,
            cancellationToken))
        {
            var today = AgreementPeriods.DayOf(agreement, now);

            foreach (var balance in await _balances.GetEntitlementBalancesAsync(agreement, today, cancellationToken))
            {
                yield return new AgreementBalanceRow(agreement, balance);
            }
        }
    }
}

/// <summary>
/// A row of the agreement balances: an entitlement of an agreement with its balance.
/// </summary>
/// <param name="Agreement">The agreement.</param>
/// <param name="Balance">The entitlement and its balance.</param>
public sealed record AgreementBalanceRow(Agreement Agreement, EntitlementBalance Balance);
