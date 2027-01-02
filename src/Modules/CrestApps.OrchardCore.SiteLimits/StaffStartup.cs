using CrestApps.OrchardCore.SiteLimits.Core.Services;
using CrestApps.OrchardCore.SiteLimits.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.SiteLimits;

/// <summary>
/// Counts the accounts that can open the admin, and refuses more than the plan has.
/// </summary>
[Feature(SiteLimitsConstants.Feature)]
[RequireFeatures(OrchardCoreFeatureIds.Users, OrchardCoreFeatureIds.Roles)]
public sealed class StaffStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<StaffAccounts>();
        services.AddSiteUsageMeter<StaffUsageMeter>();
        services.AddScoped<IUserValidator<IUser>, StaffLimitUserValidator>();
    }
}
