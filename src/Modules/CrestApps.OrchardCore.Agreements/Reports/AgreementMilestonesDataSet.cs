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
/// One row per milestone of each fixed-price agreement, for users who may see agreement money
/// (<see cref="AgreementsPermissions.ViewAgreementFinancials"/>) of the accounts they may see: what is due, when or on
/// which project milestone, and whether it is billed.
/// </summary>
public sealed class AgreementMilestonesDataSet : IndexedReportDataSet<Agreement, AgreementIndex, AgreementMilestoneRow>, IAgreementsReportDataSet
{
    /// <summary>
    /// The data set's name.
    /// </summary>
    public const string DataSetName = "AgreementMilestones";

    private readonly IAgreementAccessService _access;

    /// <summary>
    /// Initializes a new instance of the <see cref="AgreementMilestonesDataSet"/> class.
    /// </summary>
    public AgreementMilestonesDataSet(
        ISession session,
        IAuthorizationService authorizationService,
        IAgreementAccessService access,
        IStringLocalizer<AgreementMilestonesDataSet> stringLocalizer)
        : base(
            new DataSetDescriptor(DataSetName, stringLocalizer["Agreement milestones"], stringLocalizer["One row per milestone of each fixed-price agreement: its amount, when it is due and whether it is billed."]),
            session,
            authorizationService,
            AgreementsConstants.CollectionName,
            AgreementsPermissions.ViewAgreementFinancials,
            AgreementsPermissions.ViewAccountAgreements)
    {
        _access = access;

        var S = stringLocalizer;
        var agreement = S["Agreement"].Value;
        var milestone = S["Milestone"].Value;

        AddField(AgreementRegisterDataSet.AgreementIdField, S["Agreement ID"], DataFieldType.Text, row => row.Agreement.ItemId, agreement)
            .Identifier(new DataFieldReference(AgreementsReportDataSource.Name, AgreementRegisterDataSet.DataSetName, AgreementRegisterDataSet.AgreementIdField));
        AddField("Number", S["Number"], DataFieldType.Text, row => row.Agreement.Number, agreement);
        AddField("Status", S["Status"], DataFieldType.Text, row => row.Agreement.Status.ToString(), agreement);
        AddField("AccountId", S["Account ID"], DataFieldType.Text, row => row.Agreement.AccountId, agreement);
        AddField("Currency", S["Currency"], DataFieldType.Text, row => row.Agreement.Currency, agreement);
        AddField("MilestoneId", S["Milestone ID"], DataFieldType.Text, row => row.Milestone.Id, milestone);
        AddField("Name", S["Name"], DataFieldType.Text, row => row.Milestone.Name, milestone);
        AddField("Amount", S["Amount"], DataFieldType.Decimal, row => row.Milestone.Amount, milestone);
        AddField("MilestoneStatus", S["Milestone status"], DataFieldType.Text, row => row.Milestone.Status.ToString(), milestone);
        AddField("DueDate", S["Due date"], DataFieldType.Date, row => row.Milestone.DueDate?.ToDateTime(TimeOnly.MinValue), milestone);
        AddField("DueOn", S["Due on"], DataFieldType.Text, row => row.Milestone.DueOn, milestone).Description = S["The project milestone whose achievement makes it billable."].Value;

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
    }

    /// <inheritdoc/>
    protected override Task<Func<IQueryIndex<AgreementIndex>, IQueryIndex<AgreementIndex>>> RestrictAsync(DataSourceContext context, CancellationToken cancellationToken)
        => AgreementReportScope.RestrictAgreementsAsync(_access, context, cancellationToken);

    /// <inheritdoc/>
    protected override IEnumerable<AgreementMilestoneRow> GetRows(Agreement document)
        => (document.Milestones ?? []).Select(milestone => new AgreementMilestoneRow(document, milestone));
}

/// <summary>
/// A milestone of an agreement.
/// </summary>
/// <param name="Agreement">The agreement.</param>
/// <param name="Milestone">The milestone.</param>
public sealed record AgreementMilestoneRow(Agreement Agreement, AgreementMilestone Milestone);
