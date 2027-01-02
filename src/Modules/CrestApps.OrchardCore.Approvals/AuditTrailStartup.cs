using CrestApps.Core.Services;
using CrestApps.OrchardCore.Approvals.Models;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Approvals;

/// <summary>
/// Writes approval policy changes to the Audit Trail.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.AuditTrail)]
public sealed class AuditTrailStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddTransient<Microsoft.Extensions.Options.IConfigureOptions<global::OrchardCore.AuditTrail.Services.Models.AuditTrailOptions>, AuditTrail.ApprovalsAuditTrailEvents>();
        services.AddScoped<CrestApps.Core.Services.ICatalogEntryHandler<ApprovalPolicy>, AuditTrail.ApprovalPolicyAuditTrailHandler>();
    }
}
