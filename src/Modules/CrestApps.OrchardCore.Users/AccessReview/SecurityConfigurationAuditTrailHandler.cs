using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Extensions.Features;
using OrchardCore.Environment.Shell;
using OrchardCore.Security;
using OrchardCore.Security.Permissions;
using OrchardCore.Security.Services;

namespace CrestApps.OrchardCore.Users.AccessReview;

/// <summary>
/// Writes role and feature changes to the Audit Trail.
/// </summary>
internal sealed class SecurityConfigurationAuditTrailHandler : FeatureEventHandler, IRoleCreatedEventHandler, IRoleUpdatedEventHandler, IRoleRemovedEventHandler
{
    private readonly SecurityConfigurationAuditTrailRecorder _recorder;
    private readonly IServiceProvider _serviceProvider;

    public SecurityConfigurationAuditTrailHandler(SecurityConfigurationAuditTrailRecorder recorder, IServiceProvider serviceProvider)
    {
        _recorder = recorder;
        _serviceProvider = serviceProvider;
    }

    public Task RoleCreatedAsync(string roleName)
        => _recorder.RecordAsync(SecurityConfigurationAuditTrailEvents.RoleCreated, roleName);

    public async Task RoleUpdatedAsync(string roleName)
    {
        // The role service is resolved here, as the role store raises this event and the service reads the store.
        var roleService = _serviceProvider.GetService<IRoleService>();
        var claims = roleService is null ? [] : await roleService.GetRoleClaimsAsync(roleName);
        var permissions = claims
            .Where(claim => claim.Type == Permission.ClaimType)
            .Select(claim => claim.Value)
            .Order(StringComparer.Ordinal)
            .ToList();

        await _recorder.RecordAsync(SecurityConfigurationAuditTrailEvents.RoleUpdated, roleName, permissions);
    }

    public Task RoleRemovedAsync(string roleName)
        => _recorder.RecordAsync(SecurityConfigurationAuditTrailEvents.RoleRemoved, roleName);

    // Recorded while the shell that is changing still runs, so the Audit Trail is on to record it, the last time for a
    // feature that turns it off.
    public override Task EnablingAsync(IFeatureInfo feature)
        => _recorder.RecordAsync(SecurityConfigurationAuditTrailEvents.FeatureEnabled, feature.Id);

    public override Task DisablingAsync(IFeatureInfo feature)
        => _recorder.RecordAsync(SecurityConfigurationAuditTrailEvents.FeatureDisabled, feature.Id);
}
