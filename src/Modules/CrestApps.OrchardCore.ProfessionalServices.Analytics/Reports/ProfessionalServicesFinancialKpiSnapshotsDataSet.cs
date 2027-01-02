using CrestApps.OrchardCore.ProfessionalServices.Analytics.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using OrchardCore.DataSources;
using OrchardCore.Security.Permissions;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Reports;

/// <summary>
/// The financial KPIs of each snapshot, read only with <see cref="ProfessionalServicesAnalyticsPermissions.ViewProfessionalServicesFinancials"/> and
/// <see cref="ProfessionalServicesAnalyticsPermissions.ViewSiteWideProfessionalServicesTrends"/>.
/// </summary>
public sealed class ProfessionalServicesFinancialKpiSnapshotsDataSet : ProfessionalServicesKpiSnapshotDataSet
{
    /// <summary>The name of the data set.</summary>
    public const string DataSetName = "FinancialKpiSnapshots";

    /// <summary>
    /// Initializes a new instance of the <see cref="ProfessionalServicesFinancialKpiSnapshotsDataSet"/> class.
    /// </summary>
    public ProfessionalServicesFinancialKpiSnapshotsDataSet(ISession session, IAuthorizationService authorizationService, IStringLocalizer<ProfessionalServicesFinancialKpiSnapshotsDataSet> stringLocalizer)
        : base(
            new DataSetDescriptor(DataSetName, stringLocalizer["Professional services financial KPI snapshots"], stringLocalizer["One row per day: the financial KPIs of the month to date up to that day, for the whole site."]),
            session,
            authorizationService,
            stringLocalizer,
            [
                (ProfessionalServicesKpiNames.RealizationPercent, stringLocalizer["Realization %"]),
                (ProfessionalServicesKpiNames.Mrr, stringLocalizer["MRR"]),
                (ProfessionalServicesKpiNames.Arr, stringLocalizer["ARR"]),
                (ProfessionalServicesKpiNames.ChurnPercent, stringLocalizer["Churn %"]),
                (ProfessionalServicesKpiNames.UnbilledWip, stringLocalizer["Unbilled work"]),
                (ProfessionalServicesKpiNames.Receivables, stringLocalizer["Receivables"]),
                (ProfessionalServicesKpiNames.Dso, stringLocalizer["DSO (days)"]),
            ],
            ProfessionalServicesAnalyticsPermissions.ViewProfessionalServicesFinancials)
    {
    }
}
