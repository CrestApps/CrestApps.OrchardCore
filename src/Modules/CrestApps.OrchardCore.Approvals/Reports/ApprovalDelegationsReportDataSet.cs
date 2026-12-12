using System.Linq.Expressions;
using CrestApps.OrchardCore.Approvals.Core.Indexes;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Reports.DataSources;
using CrestApps.OrchardCore.Reports.Designer.DataSources;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using OrchardCore.DataSources;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Approvals.Reports;

/// <summary>
/// One row per approval delegation: whose approvals were handed to whom, for which days and types. Read by people who
/// manage delegations.
/// </summary>
public sealed class ApprovalDelegationsReportDataSet : IndexedReportDataSet<ApprovalDelegation, ApprovalDelegationIndex>, IApprovalsReportDataSet
{
    /// <summary>
    /// The data set's technical name.
    /// </summary>
    public const string DataSetName = "ApprovalDelegations";

    /// <summary>
    /// Initializes a new instance of the <see cref="ApprovalDelegationsReportDataSet"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ApprovalDelegationsReportDataSet(ISession session, IAuthorizationService authorizationService, IStringLocalizer<ApprovalDelegationsReportDataSet> stringLocalizer)
        : base(
            new DataSetDescriptor(DataSetName, stringLocalizer["Approval delegations"], stringLocalizer["One row per approval delegation: whose approvals were handed to whom, for which days and types."]),
            session,
            authorizationService,
            ApprovalsConstants.CollectionName,
            ApprovalsPermissions.ManageApprovalDelegations)
    {
        var S = stringLocalizer;
        var group = S["Delegation"].Value;
        var dates = S["Dates"].Value;

        AddField("ItemId", S["ID"], DataFieldType.Text, record => record.ItemId, group).Identifier();
        AddField("DelegatorUserId", S["Approver ID"], DataFieldType.Text, record => record.DelegatorUserId, group);
        AddField("DelegatorName", S["Approver"], DataFieldType.Text, record => record.DelegatorName, group);
        AddField("DelegateUserId", S["Delegate ID"], DataFieldType.Text, record => record.DelegateUserId, group);
        AddField("DelegateName", S["Delegate"], DataFieldType.Text, record => record.DelegateName, group);
        AddField("Types", S["Approval types"], DataFieldType.Text, record => string.Join(", ", record.Types ?? []), group).Description = S["Empty for every type."].Value;
        AddField("Note", S["Note"], DataFieldType.Text, record => record.Note, group);
        AddField("StartsOn", S["First day"], DataFieldType.Date, record => record.StartsOn.ToDateTime(TimeOnly.MinValue), dates);
        AddField("EndsOn", S["Last day"], DataFieldType.Date, record => record.EndsOn.ToDateTime(TimeOnly.MinValue), dates);
        AddField("Days", S["Days"], DataFieldType.Integer, record => record.EndsOn.DayNumber - record.StartsOn.DayNumber + 1, dates);
        AddField("CreatedUtc", S["Added"], DataFieldType.DateTime, record => record.CreatedUtc, dates);

        CompleteDescription();
    }

    /// <inheritdoc />
    protected override (string Field, Expression<Func<ApprovalDelegationIndex, DateTime>> Column)? DateColumn
        => ("CreatedUtc", index => index.CreatedUtc);

    /// <inheritdoc />
    protected override IReadOnlyDictionary<string, Expression<Func<ApprovalDelegationIndex, string>>> KeyColumns =>
        new Dictionary<string, Expression<Func<ApprovalDelegationIndex, string>>>(StringComparer.Ordinal)
        {
            ["ItemId"] = index => index.ItemId,
            ["DelegatorUserId"] = index => index.DelegatorUserId,
            ["DelegateUserId"] = index => index.DelegateUserId,
        };
}
