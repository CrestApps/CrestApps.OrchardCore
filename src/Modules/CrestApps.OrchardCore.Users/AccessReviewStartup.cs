using CrestApps.OrchardCore.Users.AccessReview;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.DataSources;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Users;

/// <summary>
/// The access review: its permission and its data source, for reports and data pipelines.
/// </summary>
[Feature(UsersConstants.Feature.AccessReview)]
public sealed class AccessReviewStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddPermissionProvider<AccessReviewPermissionProvider>();
        services.TryAddScoped<IAccessReviewSignIns, NoAccessReviewSignIns>();
        services.AddDataSource<AccessReviewDataSource>();
        services.AddScoped<IAccessReviewDataSet, AccessReviewUsersDataSet>();
        services.AddScoped<IAccessReviewDataSet, AccessReviewRolePermissionsDataSet>();
        services.AddScoped<IAccessReviewDataSet, AccessReviewMembershipsDataSet>();
    }
}
