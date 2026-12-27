using OrchardCore;
using OrchardCore.Localization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Psa.Analytics;

/// <summary>
/// The permissions of PSA Analytics.
/// </summary>
public static class PsaAnalyticsPermissions
{
    /// <summary>
    /// Sees the financial KPIs: realization, effective hourly rate, agreement profitability, recurring revenue,
    /// project margin, unbilled work, receivables and DSO. Implies <see cref="ViewPsaAnalytics"/>.
    /// </summary>
    public static readonly Permission ViewPsaFinancials = new(
        "ViewPsaFinancials",
        LocalizationSource.Create("View PSA financial KPIs", typeof(PsaAnalyticsPermissions)),
        isSecurityCritical: true);

    /// <summary>
    /// Sees the service and delivery KPIs, each computed from the records the person may see.
    /// </summary>
    public static readonly Permission ViewPsaAnalytics = new(
        "ViewPsaAnalytics",
        LocalizationSource.Create("View PSA KPIs", typeof(PsaAnalyticsPermissions)),
        [ViewPsaFinancials]);

    /// <summary>
    /// Sees the KPIs of the whole site: the nightly snapshots and the trends drawn from them, which are computed over every
    /// record whatever the person may see. It opens nothing on its own: the service and delivery KPIs also need
    /// <see cref="ViewPsaAnalytics"/>, the financial ones <see cref="ViewPsaFinancials"/>.
    /// </summary>
    public static readonly Permission ViewSiteWidePsaTrends = new(
        "ViewSiteWidePsaTrends",
        LocalizationSource.Create("View PSA trends for the whole site", typeof(PsaAnalyticsPermissions)),
        isSecurityCritical: true);

    /// <summary>
    /// Dismisses the insight cards, marks them handled, opens them again and explains them with AI. The cards are shared,
    /// so it changes what everyone sees; it reaches only the cards the person sees with every reason, and seeing cards
    /// needs <see cref="ViewPsaAnalytics"/>.
    /// </summary>
    public static readonly Permission ManagePsaInsights = new(
        "ManagePsaInsights",
        LocalizationSource.Create("Manage PSA insights", typeof(PsaAnalyticsPermissions)));

    /// <summary>
    /// Sets the thresholds of the insight cards under Settings &gt; PSA analytics.
    /// </summary>
    public static readonly Permission ManagePsaAnalyticsSettings = new(
        "ManagePsaAnalyticsSettings",
        LocalizationSource.Create("Manage PSA analytics settings", typeof(PsaAnalyticsPermissions)));
}

internal sealed class PsaAnalyticsPermissionProvider : IPermissionProvider
{
    private readonly IEnumerable<Permission> _allPermissions =
    [
        PsaAnalyticsPermissions.ViewPsaAnalytics,
        PsaAnalyticsPermissions.ViewPsaFinancials,
        PsaAnalyticsPermissions.ViewSiteWidePsaTrends,
        PsaAnalyticsPermissions.ManagePsaInsights,
        PsaAnalyticsPermissions.ManagePsaAnalyticsSettings,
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
