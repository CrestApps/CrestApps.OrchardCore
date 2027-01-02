using CrestApps.OrchardCore.Users.AccessReview;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Modules;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Users;

/// <summary>
/// Reads each user's last sign-in from the Audit Trail, where Orchard Core's Users Audit Trail feature records it.
/// </summary>
[Feature(UsersConstants.Feature.AccessReview)]
[RequireFeatures(OrchardCoreFeatureIds.AuditTrail)]
public sealed class AccessReviewAuditTrailStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
        => services.Replace(ServiceDescriptor.Scoped<IAccessReviewSignIns, AuditTrailAccessReviewSignIns>());
}
