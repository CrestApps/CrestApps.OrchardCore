using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tests.Psa;

/// <summary>
/// The PSA permissions that reach money, cost, security settings or who may see what are security critical, so Orchard
/// Core never lets them be given to everyone (the Anonymous and Authenticated roles) and lists them apart.
/// </summary>
public sealed class PsaSecurityCriticalPermissionsTests
{
    public static TheoryData<string, Permission> Permissions => new()
    {
        { "ManageSessionPolicy", global::CrestApps.OrchardCore.Users.Core.UserPermissions.ManageSessionPolicy },
        { "ViewAccessReview", global::CrestApps.OrchardCore.Users.Core.UserPermissions.ViewAccessReview },
        { "ManageRates", global::CrestApps.OrchardCore.Rates.RatesPermissions.ManageRates },
        { "ViewCostRates", global::CrestApps.OrchardCore.Rates.RatesPermissions.ViewCostRates },
        { "ViewPsaFinancials", global::CrestApps.OrchardCore.Psa.Analytics.PsaAnalyticsPermissions.ViewPsaFinancials },
        { "ViewSiteWidePsaTrends", global::CrestApps.OrchardCore.Psa.Analytics.PsaAnalyticsPermissions.ViewSiteWidePsaTrends },
        { "RequestAISuggestions", global::CrestApps.OrchardCore.AI.Suggestions.AISuggestionsPermissions.RequestAISuggestions },
        { "ApproveChangeOrders", global::CrestApps.OrchardCore.Projects.ProjectsPermissions.ApproveChangeOrders },
        { "ManageAccountTeams", global::CrestApps.OrchardCore.Accounts.AccountsPermissions.ManageAccountTeams },
    };

    [Theory]
    [MemberData(nameof(Permissions))]
    public void IsSecurityCritical(string name, Permission permission)
    {
        Assert.Equal(name, permission.Name);
        Assert.True(permission.IsSecurityCritical, $"{name} is not security critical.");
    }
}
