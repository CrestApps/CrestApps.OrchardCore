using CrestApps.OrchardCore.ProfessionalServices.Analytics.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using OrchardCore.DataSources;
using OrchardCore.Security.Permissions;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Reports;

/// <summary>
/// The service and delivery KPIs of each snapshot, read only with <see cref="ProfessionalServicesAnalyticsPermissions.ViewProfessionalServicesAnalytics"/>
/// and <see cref="ProfessionalServicesAnalyticsPermissions.ViewSiteWideProfessionalServicesTrends"/>.
/// </summary>
public sealed class ProfessionalServicesKpiSnapshotsDataSet : ProfessionalServicesKpiSnapshotDataSet
{
    /// <summary>The name of the data set.</summary>
    public const string DataSetName = "KpiSnapshots";

    /// <summary>
    /// Initializes a new instance of the <see cref="ProfessionalServicesKpiSnapshotsDataSet"/> class.
    /// </summary>
    public ProfessionalServicesKpiSnapshotsDataSet(ISession session, IAuthorizationService authorizationService, IStringLocalizer<ProfessionalServicesKpiSnapshotsDataSet> stringLocalizer)
        : base(
            new DataSetDescriptor(DataSetName, stringLocalizer["Professional services KPI snapshots"], stringLocalizer["One row per day: the service and delivery KPIs of the month to date up to that day, for the whole site."]),
            session,
            authorizationService,
            stringLocalizer,
            [
                (ProfessionalServicesKpiNames.UtilizationPercent, stringLocalizer["Utilization %"]),
                (ProfessionalServicesKpiNames.SlaAttainmentPercent, stringLocalizer["Service level attainment %"]),
                (ProfessionalServicesKpiNames.FirstResponseMedianMinutes, stringLocalizer["Median first response (minutes)"]),
                (ProfessionalServicesKpiNames.ResolutionMedianMinutes, stringLocalizer["Median resolution (minutes)"]),
                (ProfessionalServicesKpiNames.FirstContactResolutionPercent, stringLocalizer["First contact resolution %"]),
                (ProfessionalServicesKpiNames.CsatAverage, stringLocalizer["Average CSAT"]),
                (ProfessionalServicesKpiNames.ReopenPercent, stringLocalizer["Reopen rate %"]),
                (ProfessionalServicesKpiNames.OpenTickets, stringLocalizer["Open tickets"]),
                (ProfessionalServicesKpiNames.TimeApprovalCompliancePercent, stringLocalizer["Time approval compliance %"]),
                (ProfessionalServicesKpiNames.ChangeSuccessPercent, stringLocalizer["Change success rate %"]),
            ],
            ProfessionalServicesAnalyticsPermissions.ViewProfessionalServicesAnalytics)
    {
    }
}
