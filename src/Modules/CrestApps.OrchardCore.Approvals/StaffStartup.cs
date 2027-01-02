using CrestApps.Core.Services;
using CrestApps.OrchardCore.Approvals.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Approvals;

/// <summary>
/// The approver rules of Staff: the subject's manager and named staff members.
/// </summary>
[RequireFeatures(CrestApps.OrchardCore.Staff.StaffConstants.Features.Staff)]
public sealed class StaffStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddApproverRuleProvider<Services.ManagerApproverRuleProvider>();
        services.AddApproverRuleProvider<Services.StaffApproverRuleProvider>();
    }
}
