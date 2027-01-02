using OrchardCore;
using OrchardCore.Localization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.ProfessionalServices.Analytics;

/// <summary>
/// The permissions of Professional Services Analytics.
/// </summary>
public static class ProfessionalServicesAnalyticsPermissions
{
    /// <summary>
    /// Sees the financial KPIs: realization, effective hourly rate, agreement profitability, recurring revenue,
    /// project margin, unbilled work, receivables and DSO. Implies <see cref="ViewProfessionalServicesAnalytics"/>.
    /// </summary>
    public static readonly Permission ViewProfessionalServicesFinancials = new(
        "ViewProfessionalServicesFinancials",
        LocalizationSource.Create("View professional services financial KPIs", typeof(ProfessionalServicesAnalyticsPermissions)),
        isSecurityCritical: true);

    /// <summary>
    /// Sees the service and delivery KPIs, each computed from the records the person may see.
    /// </summary>
    public static readonly Permission ViewProfessionalServicesAnalytics = new(
        "ViewProfessionalServicesAnalytics",
        LocalizationSource.Create("View professional services KPIs", typeof(ProfessionalServicesAnalyticsPermissions)),
        [ViewProfessionalServicesFinancials]);

    /// <summary>
    /// Sees the KPIs of the whole site: the nightly snapshots and the trends drawn from them, which are computed over every
    /// record whatever the person may see. It opens nothing on its own: the service and delivery KPIs also need
    /// <see cref="ViewProfessionalServicesAnalytics"/>, the financial ones <see cref="ViewProfessionalServicesFinancials"/>.
    /// </summary>
    public static readonly Permission ViewSiteWideProfessionalServicesTrends = new(
        "ViewSiteWideProfessionalServicesTrends",
        LocalizationSource.Create("View professional services trends for the whole site", typeof(ProfessionalServicesAnalyticsPermissions)),
        isSecurityCritical: true);

    /// <summary>
    /// Dismisses the insight cards, marks them handled, opens them again and explains them with AI. The cards are shared,
    /// so it changes what everyone sees; it reaches only the cards the person sees with every reason, and seeing cards
    /// needs <see cref="ViewProfessionalServicesAnalytics"/>.
    /// </summary>
    public static readonly Permission ManageProfessionalServicesInsights = new(
        "ManageProfessionalServicesInsights",
        LocalizationSource.Create("Manage professional services insights", typeof(ProfessionalServicesAnalyticsPermissions)));

    /// <summary>
    /// Sets the thresholds of the insight cards under Settings &gt; Professional services analytics.
    /// </summary>
    public static readonly Permission ManageProfessionalServicesAnalyticsSettings = new(
        "ManageProfessionalServicesAnalyticsSettings",
        LocalizationSource.Create("Manage professional services analytics settings", typeof(ProfessionalServicesAnalyticsPermissions)));
}

internal sealed class ProfessionalServicesAnalyticsPermissionProvider : IPermissionProvider
{
    private readonly IEnumerable<Permission> _allPermissions =
    [
        ProfessionalServicesAnalyticsPermissions.ViewProfessionalServicesAnalytics,
        ProfessionalServicesAnalyticsPermissions.ViewProfessionalServicesFinancials,
        ProfessionalServicesAnalyticsPermissions.ViewSiteWideProfessionalServicesTrends,
        ProfessionalServicesAnalyticsPermissions.ManageProfessionalServicesInsights,
        ProfessionalServicesAnalyticsPermissions.ManageProfessionalServicesAnalyticsSettings,
    ];

    public Task<IEnumerable<Permission>> GetPermissionsAsync()
        => Task.FromResult(_allPermissions);

    public IEnumerable<PermissionStereotype> GetDefaultStereotypes()
        =>
        [
            new PermissionStereotype
            {
                Name = OrchardCoreConstants.Roles.Administrator,
                Permissions = _allPermissions,
            },
        ];
}
