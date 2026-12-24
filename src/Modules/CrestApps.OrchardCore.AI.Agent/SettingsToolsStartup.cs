using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Agent.Settings;
using CrestApps.OrchardCore.AI.Agent.Settings.Access;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Admin;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Agent;

/// <summary>
/// Registers the tools that list, read and change the site settings pages, through the same display drivers the
/// settings pages use. The Settings feature is always on.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Settings)]
public sealed class SettingsToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="SettingsToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public SettingsToolsStartup(IStringLocalizer<SettingsToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<ListSiteSettingsGroupsTool>(ListSiteSettingsGroupsTool.TheName)
            .WithTitle(S["List site settings groups"])
            .WithDescription(S["Lists the site settings pages the current user can manage, with group ID, title, menu path and link. Call it first to find the group ID for getSiteSettings."])
            .WithCategory(S["Site settings"])
            .AsRead()
            .RequirePermission(AdminPermissions.AccessAdminPanel)
            .Selectable();

        services.AddCoreAITool<GetSiteSettingsTool>(GetSiteSettingsTool.TheName)
            .WithTitle(S["Get site settings"])
            .WithDescription(S["Returns the current values of one settings group and a JSON schema of its editable fields. Secrets are never returned, only whether a value is set and the secret name."])
            .WithCategory(S["Site settings"])
            .AsRead()
            .RequirePolicy<ManageSiteSettingsGroupPolicy>()
            .Selectable();

        services.AddCoreAITool<UpdateSiteSettingsTool>(UpdateSiteSettingsTool.TheName)
            .WithTitle(S["Update site settings"])
            .WithDescription(S["Changes fields of one settings group; send only the fields to change, in the shape returned by getSiteSettings. Returns validation errors, or the saved values and whether the site is reloading."])
            .WithCategory(S["Site settings"])
            .AsSecurity()
            .RequirePolicy<ManageSiteSettingsGroupPolicy>()
            .Selectable();
    }
}
