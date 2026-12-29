using System.Text.Json;
using CrestApps.Core.Templates.Services;
using CrestApps.OrchardCore;
using CrestApps.OrchardCore.SiteResources;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using CrestApps.Core.AI.Extensions;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.AI.Agent.ThemeDesign;

/// <summary>
/// Tells the AI which themes are active, what the user may change, which profiles there are and what the one they work on holds.
/// </summary>
public sealed class GetThemeDesignOverviewTool : ThemeDesignTool
{
    /// <summary>
    /// The tool's name.
    /// </summary>
    public const string TheName = "getThemeDesignOverview";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {

      },
      "additionalProperties": false
    }
    """);

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Call this first when designing the theme. Returns the active front-end and admin themes, what the user may change, the appearance profiles with the one your changes go to and what it holds, the address of the page where they review and publish it, and a guide to designing an Orchard Core theme with these tools. Read the guide before you change anything.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc />
    protected override async ValueTask<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, CancellationToken cancellationToken)
    {
        var profiles = await GetProfileManager(services).ListAsync();
        var current = profiles.FirstOrDefault(profile => profile.IsCurrent);
        var themes = await services.GetRequiredService<IThemeShapeExplorer>().GetActiveThemesAsync();
        var httpContext = services.GetRequiredService<IHttpContextAccessor>().HttpContext;
        var adminPrefix = services.GetRequiredService<IOptions<AdminOptions>>().Value.AdminUrlPrefix;

        return Serialize(new
        {
            themes,
            canManageSiteTemplates = await CanAsync(services, GetTemplatesPermission(ThemeDesignScope.Site)),
            canManageAdminTemplates = await CanAsync(services, GetTemplatesPermission(ThemeDesignScope.Admin)),
            canManageSiteResources = await CanAsync(services, SiteResourcesPermissions.ManageSiteResources),
            profiles = profiles.Select(profile => new
            {
                profile.Name,
                profile.Description,
                profile.IsPublished,
                profile.HasUnpublishedChanges,
                profile.IsPreviewed,
                profile.IsCurrent,
                profile.ItemCount,
            }),
            currentProfile = current is null ? NoProfile : current.Name,
            items = await ListItemsAsync(services, _ => true),
            reviewUrl = $"{httpContext?.Request.PathBase}/{adminPrefix}/appearance-customizations" + (current is null ? string.Empty : $"/{current.ProfileId}"),
            guide = await services.GetRequiredService<ITemplateService>().RenderAsync(ThemeDesignTemplateIds.Guide, cancellationToken: cancellationToken),
        });
    }
}
