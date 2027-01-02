using System.Linq.Expressions;
using CrestApps.OrchardCore.Rates.Core.Indexes;
using CrestApps.OrchardCore.Rates.Models;
using CrestApps.OrchardCore.Reports.DataSources;
using CrestApps.OrchardCore.Reports.Designer.DataSources;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using OrchardCore.DataSources;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Rates.Reports;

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
