using Microsoft.Extensions.Options;
using OrchardCore.AuditTrail.Services.Models;

namespace CrestApps.OrchardCore.Users.AccessReview;

/// <summary>
/// The Audit Trail events of the site's security configuration, which Orchard Core's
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
