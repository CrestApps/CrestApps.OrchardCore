using CrestApps.OrchardCore.ProfessionalServices.Analytics.Indexes;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.Models;
using CrestApps.OrchardCore.Reports.DataSources;
using CrestApps.OrchardCore.Reports.Designer.DataSources;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using OrchardCore.DataSources;
using OrchardCore.Security.Permissions;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Reports;

/// <summary>
/// One row per KPI snapshot, with the KPIs of one group.
/// </summary>
public abstract class ProfessionalServicesKpiSnapshotDataSet : IndexedReportDataSet<ProfessionalServicesKpiSnapshot, KpiSnapshotIndex>, IProfessionalServicesAnalyticsReportDataSet
{
    private protected ProfessionalServicesKpiSnapshotDataSet(
        DataSetDescriptor descriptor,
        ISession session,
        IAuthorizationService authorizationService,
        IStringLocalizer stringLocalizer,
        IReadOnlyList<(string Name, LocalizedString Label)> kpis,
        Permission permission)
        : base(descriptor, session, authorizationService, ProfessionalServicesAnalyticsConstants.CollectionName, permission, ProfessionalServicesAnalyticsPermissions.ViewSiteWideProfessionalServicesTrends)
    {
        var S = stringLocalizer;
        var snapshot = S["Snapshot"].Value;
        var values = S["KPIs"].Value;

        AddField("SnapshotId", S["Snapshot ID"], DataFieldType.Text, row => row.ItemId, snapshot).Identifier();
        AddField(nameof(ProfessionalServicesKpiSnapshot.Date), S["Day"], DataFieldType.Date, row => row.Date.ToDateTime(TimeOnly.MinValue), snapshot);
        AddField(nameof(ProfessionalServicesKpiSnapshot.PeriodStart), S["Period first day"], DataFieldType.Date, row => row.PeriodStart.ToDateTime(TimeOnly.MinValue), snapshot);

        foreach (var (name, label) in kpis)
        {
            AddField(name, label, DataFieldType.Decimal, row => row.Values.GetValueOrDefault(name), values);
        }

        CompleteDescription();
    }

    /// <inheritdoc/>
    protected override IReadOnlyDictionary<string, System.Linq.Expressions.Expression<Func<KpiSnapshotIndex, string>>> KeyColumns =>
        new Dictionary<string, System.Linq.Expressions.Expression<Func<KpiSnapshotIndex, string>>>(StringComparer.Ordinal)
        {
            ["SnapshotId"] = index => index.ItemId,
        };
}
