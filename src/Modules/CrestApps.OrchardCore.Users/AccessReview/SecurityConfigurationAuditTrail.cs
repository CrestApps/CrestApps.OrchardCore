using System.Security.Claims;
using CrestApps.OrchardCore.Users.Core;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using OrchardCore.AuditTrail.Services;
using OrchardCore.AuditTrail.Services.Models;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Environment.Extensions.Features;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Modules;
using OrchardCore.Security;
using OrchardCore.Security.Permissions;
using OrchardCore.Security.Services;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Users.AccessReview;

/// <summary>
/// The Audit Trail events of the site's security configuration (PSA lane hardening-2, gap G7), which Orchard Core's
/// own Audit Trail features do not record: a role added, changed (with the permissions it now grants) or removed, a
/// feature turned on or off, and a group of site settings saved. Changes a recipe makes are recorded without a user.
/// </summary>
internal sealed class SecurityConfigurationAuditTrailEvents : IConfigureOptions<AuditTrailOptions>
{
    public const string CategoryName = "SecurityConfiguration";
    public const string RoleCreated = "RoleCreated";
    public const string RoleUpdated = "RoleUpdated";
    public const string RoleRemoved = "RoleRemoved";
    public const string FeatureEnabled = "FeatureEnabled";
    public const string FeatureDisabled = "FeatureDisabled";
    public const string SettingsSaved = "SiteSettingsSaved";

    public void Configure(AuditTrailOptions options)
    {
        options.For<SecurityConfigurationAuditTrailEvents>(CategoryName, S => S["Security configuration"])
            .WithEvent(RoleCreated, S => S["Role added"], S => S["Someone added a role."], enableByDefault: true)
            .WithEvent(RoleUpdated, S => S["Role changed"], S => S["Someone changed a role or the permissions it grants."], enableByDefault: true)
            .WithEvent(RoleRemoved, S => S["Role removed"], S => S["Someone removed a role."], enableByDefault: true)
            .WithEvent(FeatureEnabled, S => S["Feature turned on"], S => S["Someone turned a feature on."], enableByDefault: true)
            .WithEvent(FeatureDisabled, S => S["Feature turned off"], S => S["Someone turned a feature off."], enableByDefault: true)
            .WithEvent(SettingsSaved, S => S["Site settings saved"], S => S["Someone saved a group of site settings."], enableByDefault: true);
    }
}

/// <summary>
/// What the Audit Trail keeps of a security configuration change.
/// </summary>
public sealed class SecurityConfigurationAuditData
{
    /// <summary>Gets or sets the role, feature or settings group changed.</summary>
    public string Name { get; set; }

    /// <summary>Gets or sets the permissions a changed role grants now.</summary>
    public IList<string> Permissions { get; set; }
}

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

/// <summary>
/// Records a saved group of site settings, once every editor of the group has validated it: an invalid post saves
/// nothing and records nothing.
/// </summary>
internal sealed class SiteSettingsAuditTrailDisplayDriver : DisplayDriver<ISite>
{
    private readonly IHttpContextAccessor _httpContextAccessor;

    public SiteSettingsAuditTrailDisplayDriver(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }

    public override Task<IDisplayResult> UpdateAsync(ISite model, UpdateEditorContext context)
    {
        var groupId = context.GroupId;
        var modelState = context.Updater.ModelState;
        var user = _httpContextAccessor.HttpContext?.User;
        var userId = user?.FindFirstValue(ClaimTypes.NameIdentifier);
        var userName = user?.Identity?.Name;

        // The other editors of the group update after this one, so the post's validity is known only once they all ran.
        ShellScope.AddDeferredTask(scope => RecordIfSavedAsync(scope.ServiceProvider.GetRequiredService<IAuditTrailManager>(), modelState, groupId, userId, userName));

        return Task.FromResult<IDisplayResult>(null);
    }

    internal static Task RecordIfSavedAsync(IAuditTrailManager auditTrailManager, ModelStateDictionary modelState, string groupId, string userId, string userName)
    {
        if (modelState?.IsValid != true || string.IsNullOrEmpty(groupId))
        {
            return Task.CompletedTask;
        }

        return auditTrailManager.RecordEventAsync(new AuditTrailContext<SecurityConfigurationAuditData>(
            SecurityConfigurationAuditTrailEvents.SettingsSaved,
            SecurityConfigurationAuditTrailEvents.CategoryName,
            groupId,
            userId,
            userName,
            new SecurityConfigurationAuditData { Name = groupId }));
    }
}

/// <summary>
/// Writes a security configuration change to the Audit Trail as the signed-in user.
/// </summary>
internal sealed class SecurityConfigurationAuditTrailRecorder
{
    private readonly IAuditTrailManager _auditTrailManager;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public SecurityConfigurationAuditTrailRecorder(IAuditTrailManager auditTrailManager, IHttpContextAccessor httpContextAccessor)
    {
        _auditTrailManager = auditTrailManager;
        _httpContextAccessor = httpContextAccessor;
    }

    public Task RecordAsync(string name, string subject, IList<string> permissions = null)
    {
        var user = _httpContextAccessor.HttpContext?.User;

        return _auditTrailManager.RecordEventAsync(new AuditTrailContext<SecurityConfigurationAuditData>(
            name,
            SecurityConfigurationAuditTrailEvents.CategoryName,
            subject,
            userId: user?.FindFirstValue(ClaimTypes.NameIdentifier),
            userName: user?.Identity?.Name,
            new SecurityConfigurationAuditData { Name = subject, Permissions = permissions }));
    }
}

/// <summary>
/// Records role, feature and settings changes in the Audit Trail, with the Access Review, when the Audit Trail is on.
/// </summary>
[Feature(UsersConstants.Feature.AccessReview)]
[RequireFeatures(OrchardCoreFeatureIds.AuditTrail)]
public sealed class SecurityConfigurationAuditTrailStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddTransient<IConfigureOptions<AuditTrailOptions>, SecurityConfigurationAuditTrailEvents>();
        services.TryAddScoped<SecurityConfigurationAuditTrailRecorder>();
        services.TryAddScoped<SecurityConfigurationAuditTrailHandler>();
        services.AddScoped<IRoleCreatedEventHandler>(serviceProvider => serviceProvider.GetRequiredService<SecurityConfigurationAuditTrailHandler>());
        services.AddScoped<IRoleUpdatedEventHandler>(serviceProvider => serviceProvider.GetRequiredService<SecurityConfigurationAuditTrailHandler>());
        services.AddScoped<IRoleRemovedEventHandler>(serviceProvider => serviceProvider.GetRequiredService<SecurityConfigurationAuditTrailHandler>());
        services.AddScoped<IFeatureEventHandler>(serviceProvider => serviceProvider.GetRequiredService<SecurityConfigurationAuditTrailHandler>());
        services.AddDisplayDriver<ISite, SiteSettingsAuditTrailDisplayDriver>();
    }
}
