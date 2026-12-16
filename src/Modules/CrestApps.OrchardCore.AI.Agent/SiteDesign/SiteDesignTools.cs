using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.AI.Extensions;
using CrestApps.OrchardCore.AI.Agent.ContentTypes;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;
using OrchardCore.DisplayManagement.Extensions;
using OrchardCore.Environment.Extensions;
using OrchardCore.Environment.Shell;
using OrchardCore.Security.Permissions;
using OrchardCore.Shortcodes;

// "Name" and "Description" here are recipe step JSON property names, not this tool's own Name and Description.
#pragma warning disable CA1507

namespace CrestApps.OrchardCore.AI.Agent.SiteDesign;

/// <summary>
/// Reads and writes the site's themes, templates, placements and shortcode templates through Orchard Core's own
/// deployment and recipe steps, the way <c>saveAdminMenu</c> works: their stores live in Orchard Core modules this
/// module doesn't reference (issue 1412, O6). A step writes when the request ends, so a tool returns what it sent.
/// Deleting a template, a placement or a shortcode template, and copying a theme's template, wait for Orchard Core (D5).
/// </summary>
internal static class SiteDesignSteps
{
    public const string Site = "site";

    public const string Admin = "admin";

    /// <summary>
    /// Runs a deployment step and returns the object its recipe step keeps under one property, such as the templates.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="deploymentStep">The deployment step type, such as <c>AllTemplatesDeploymentStep</c>.</param>
    /// <param name="recipeStep">The name of the recipe step it writes, such as <c>Templates</c>.</param>
    /// <param name="property">The property of that step, or <see langword="null"/> for the whole step.</param>
    /// <returns>The object, or <see langword="null"/> when the step's feature (or Deployment) is off.</returns>
    public static async Task<JsonObject> ReadAsync(IServiceProvider services, string deploymentStep, string recipeStep, string property)
    {
        var steps = await DeploymentPlanRunner.RunStepAsync(services, deploymentStep);
        var step = steps?.FirstOrDefault(candidate => string.Equals(candidate["name"]?.GetValue<string>(), recipeStep, StringComparison.OrdinalIgnoreCase));

        if (step is null)
        {
            return null;
        }

        return property is null ? step : step[property] as JsonObject ?? [];
    }

    public static (string DeploymentStep, string RecipeStep, Permission Permission) GetTemplateKind(string kind)
        => kind == Admin
            ? ("AllAdminTemplatesDeploymentStep", "AdminTemplates", OrchardCorePermissions.ManageAdminTemplates)
            : ("AllTemplatesDeploymentStep", "Templates", OrchardCorePermissions.ManageTemplates);

    public static string ReadKind(AIFunctionArguments arguments)
    {
        arguments.TryGetFirstString("kind", out var kind);

        return kind?.Trim().ToLowerInvariant() switch
        {
            null or "" or Site => Site,
            Admin => Admin,
            _ => null,
        };
    }

    public static string Text(JsonNode node, string name)
        => node?[name] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    /// <summary>
    /// Returns whether a theme is made for the admin, which its tags say, as the Themes page reads it.
    /// </summary>
    public static bool IsAdminTheme(IExtensionInfo theme)
        => theme.Manifest.Tags.Contains(Admin, StringComparer.OrdinalIgnoreCase);

    public static string FeatureOff(string what)
        => $"Nothing was done: the {what} feature, or Deployment, is off on this site.";
}

/// <summary>
/// Lists the site and admin themes, with which ones are enabled and which are the current site and admin theme.
/// </summary>
public sealed class ListThemesTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "listThemes";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>("""{"type":"object","properties":{},"additionalProperties":false}""");

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Lists the site and admin themes with which are enabled and which are the current site and admin theme.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object> { ["Strict"] = false };

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var services = arguments.Services;

        if (!await AgentToolAuthorization.IsAuthorizedAsync(services, OrchardCorePermissions.ApplyTheme))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        var current = await SiteDesignSteps.ReadAsync(services, "ThemesDeploymentStep", "Themes", null);

        if (current is null)
        {
            return SiteDesignSteps.FeatureOff("Themes");
        }

        var enabled = (await services.GetRequiredService<IShellFeaturesManager>().GetEnabledFeaturesAsync())
            .Select(feature => feature.Id)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var siteTheme = SiteDesignSteps.Text(current, "Site");
        var adminTheme = SiteDesignSteps.Text(current, "Admin");

        var themes = services.GetRequiredService<IExtensionManager>().GetExtensions()
            .Where(extension => extension.IsTheme())
            .OrderBy(extension => extension.Manifest.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(extension => new
            {
                id = extension.Id,
                name = extension.Manifest.Name,
                description = extension.Manifest.Description,
                isAdminTheme = SiteDesignSteps.IsAdminTheme(extension),
                enabled = enabled.Contains(extension.Id),
                current = string.Equals(extension.Id, siteTheme, StringComparison.OrdinalIgnoreCase)
                    ? "site"
                    : string.Equals(extension.Id, adminTheme, StringComparison.OrdinalIgnoreCase) ? "admin" : null,
            })
            .ToList();

        return AgentToolResults.Json(new { siteTheme, adminTheme, themes });
    }
}

/// <summary>
/// Makes a theme the current site or admin theme through Orchard Core's <c>Themes</c> recipe step, as the Themes page
/// does. The theme must be enabled first.
/// </summary>
public sealed class SetThemeTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "setTheme";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "themeId": { "type": "string", "description": "The theme's id, from listThemes." },
        "kind": { "type": "string", "enum": ["site", "admin"], "description": "Whether it becomes the site theme or the admin theme. Left out, what the theme is made for; a theme made for the other one is refused." }
      },
      "required": ["themeId"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Makes an enabled theme the current site or admin theme. Every visitor, or every admin user, sees it at once.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object> { ["Strict"] = false };

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var services = arguments.Services;

        if (!await AgentToolAuthorization.IsAuthorizedAsync(services, OrchardCorePermissions.ApplyTheme))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        var kind = SiteDesignSteps.ReadKind(arguments);

        if (kind is null)
        {
            return "Nothing was changed: kind must be site or admin.";
        }

        arguments.TryGetFirstString("themeId", out var themeId);

        var theme = string.IsNullOrWhiteSpace(themeId)
            ? null
            : services.GetRequiredService<IExtensionManager>().GetExtensions()
                .FirstOrDefault(extension => extension.IsTheme() && string.Equals(extension.Id, themeId.Trim(), StringComparison.OrdinalIgnoreCase));

        if (theme is null)
        {
            return $"Nothing was changed: there is no theme '{themeId}'. Use listThemes to find it.";
        }

        // As on the Themes page, the theme itself says whether it is for the site or the admin.
        var themeKind = SiteDesignSteps.IsAdminTheme(theme) ? SiteDesignSteps.Admin : SiteDesignSteps.Site;

        if (kind != themeKind && arguments.TryGetFirstString("kind", out var asked) && !string.IsNullOrWhiteSpace(asked))
        {
            return $"Nothing was changed: '{theme.Manifest.Name}' is {(themeKind == SiteDesignSteps.Admin ? "an admin" : "a site")} theme, so it can't be the {kind} theme. Use listThemes to find one.";
        }

        kind = themeKind;

        if (!await services.GetRequiredService<IShellFeaturesManager>().IsFeatureEnabledAsync(theme.Id))
        {
            return $"Nothing was changed: the theme '{theme.Manifest.Name}' is not enabled. Enable it first with enableSiteFeature.";
        }

        if (await SiteDesignSteps.ReadAsync(services, "ThemesDeploymentStep", "Themes", null) is null)
        {
            return SiteDesignSteps.FeatureOff("Themes");
        }

        var errors = await RecipeStepRunner.RunAsync(services, "Themes", new JsonObject
        {
            ["name"] = "Themes",
            [kind == SiteDesignSteps.Admin ? "Admin" : "Site"] = theme.Id,
        });

        if (errors.Count > 0)
        {
            return $"Nothing was changed: {string.Join(" ", errors)}";
        }

        return AgentToolResults.Json(new
        {
            changed = true,
            kind,
            themeId = theme.Id,
            name = theme.Manifest.Name,
            note = kind == SiteDesignSteps.Admin ? "Admin pages use it from the next page load." : "Visitors see it from the next page load.",
        });
    }
}

/// <summary>
/// Lists the Liquid template overrides of the site or the admin, with their descriptions.
/// </summary>
public sealed class ListTemplatesTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "listTemplates";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "kind": { "type": "string", "enum": ["site", "admin"], "description": "site templates (the default) or admin templates." }
      },
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Lists the Liquid template overrides of the site or the admin, by shape name, with their descriptions.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object> { ["Strict"] = false };

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var kind = SiteDesignSteps.ReadKind(arguments);

        if (kind is null)
        {
            return "Nothing was listed: kind must be site or admin.";
        }

        var (deploymentStep, recipeStep, permission) = SiteDesignSteps.GetTemplateKind(kind);

        if (!await AgentToolAuthorization.IsAuthorizedAsync(arguments.Services, permission))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        var templates = await SiteDesignSteps.ReadAsync(arguments.Services, deploymentStep, recipeStep, recipeStep);

        if (templates is null)
        {
            return SiteDesignSteps.FeatureOff(kind == SiteDesignSteps.Admin ? "Admin Templates" : "Templates");
        }

        return AgentToolResults.Json(new
        {
            kind,
            templates = templates
                .OrderBy(template => template.Key, StringComparer.OrdinalIgnoreCase)
                .Select(template => new { name = template.Key, description = SiteDesignSteps.Text(template.Value, "Description") })
                .ToList(),
            note = "Read one with getTemplate. listShapeAlternates and inspectContentItemShapes give the shape names a template can override.",
        });
    }
}

/// <summary>
/// Reads one Liquid template override, its content and description.
/// </summary>
public sealed class GetTemplateTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "getTemplate";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "name": { "type": "string", "description": "The template's shape name, from listTemplates." },
        "kind": { "type": "string", "enum": ["site", "admin"], "description": "site (the default) or admin." }
      },
      "required": ["name"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Reads one Liquid template override of the site or the admin: its content and description.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object> { ["Strict"] = false };

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var kind = SiteDesignSteps.ReadKind(arguments);

        if (kind is null)
        {
            return "Nothing was read: kind must be site or admin.";
        }

        var (deploymentStep, recipeStep, permission) = SiteDesignSteps.GetTemplateKind(kind);

        if (!await AgentToolAuthorization.IsAuthorizedAsync(arguments.Services, permission))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        arguments.TryGetFirstString("name", out var name);

        var templates = await SiteDesignSteps.ReadAsync(arguments.Services, deploymentStep, recipeStep, recipeStep);

        if (templates is null)
        {
            return SiteDesignSteps.FeatureOff(kind == SiteDesignSteps.Admin ? "Admin Templates" : "Templates");
        }

        var template = templates.FirstOrDefault(entry => string.Equals(entry.Key, name?.Trim(), StringComparison.OrdinalIgnoreCase));

        if (template.Value is null)
        {
            return $"Nothing was read: there is no {kind} template '{name}'. Use listTemplates to find it.";
        }

        return AgentToolResults.Json(new
        {
            kind,
            name = template.Key,
            description = SiteDesignSteps.Text(template.Value, "Description"),
            content = SiteDesignSteps.Text(template.Value, "Content"),
        });
    }
}

/// <summary>
/// Creates or changes a Liquid template override of the site or the admin through Orchard Core's <c>Templates</c> or
/// <c>AdminTemplates</c> recipe step. The template goes live at once, so the Liquid is checked first.
/// </summary>
public sealed class SaveTemplateTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "saveTemplate";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "name": { "type": "string", "description": "The shape name the template overrides, such as Content__BlogPost (listShapeAlternates gives them)." },
        "content": { "type": "string", "description": "The Liquid of the template." },
        "description": { "type": "string" },
        "kind": { "type": "string", "enum": ["site", "admin"], "description": "site (the default) or admin." }
      },
      "required": ["name", "content"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Creates or changes a Liquid template override of the site or the admin; it goes live at once.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object> { ["Strict"] = false };

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var services = arguments.Services;
        var kind = SiteDesignSteps.ReadKind(arguments);

        if (kind is null)
        {
            return "Nothing was saved: kind must be site or admin.";
        }

        var (deploymentStep, recipeStep, permission) = SiteDesignSteps.GetTemplateKind(kind);

        if (!await AgentToolAuthorization.IsAuthorizedAsync(services, permission))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        arguments.TryGetFirstString("name", out var name);
        arguments.TryGetFirstString("content", out var content);
        arguments.TryGetFirstString("description", out var description);

        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(content))
        {
            return "Nothing was saved: give the template's name and content.";
        }

        var templates = await SiteDesignSteps.ReadAsync(services, deploymentStep, recipeStep, recipeStep);

        if (templates is null)
        {
            return SiteDesignSteps.FeatureOff(kind == SiteDesignSteps.Admin ? "Admin Templates" : "Templates");
        }

        // As the template editor: Liquid that doesn't parse is refused.
        var liquid = services.GetService<global::OrchardCore.Liquid.ILiquidTemplateManager>();

        if (liquid is not null && !liquid.Validate(content, out var liquidErrors))
        {
            return $"Nothing was saved: the Liquid is not valid: {string.Join(" ", liquidErrors)}";
        }

        var existing = templates.FirstOrDefault(entry => string.Equals(entry.Key, name.Trim(), StringComparison.OrdinalIgnoreCase));
        var key = existing.Key ?? name.Trim();

        var errors = await RecipeStepRunner.RunAsync(services, recipeStep, new JsonObject
        {
            ["name"] = recipeStep,
            [recipeStep] = new JsonObject
            {
                [key] = new JsonObject
                {
                    ["Content"] = content,
                    ["Description"] = description ?? SiteDesignSteps.Text(existing.Value, "Description"),
                },
            },
        });

        if (errors.Count > 0)
        {
            return $"Nothing was saved: {string.Join(" ", errors)}";
        }

        return AgentToolResults.Json(new
        {
            saved = true,
            created = existing.Value is null,
            kind,
            name = key,
            note = "The template is live from the next page that renders this shape.",
        });
    }
}

/// <summary>
/// Lists the placement rules of the Placements feature, by shape type.
/// </summary>
public sealed class ListPlacementsTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "listPlacements";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "shapeType": { "type": "string", "description": "Only the rules of this shape type." }
      },
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Lists the placement rules by shape type: where each shape goes (zone and position) and the conditions of each rule.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object> { ["Strict"] = false };

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        if (!await AgentToolAuthorization.IsAuthorizedAsync(arguments.Services, OrchardCorePermissions.ManagePlacements))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        var placements = await SiteDesignSteps.ReadAsync(arguments.Services, "PlacementsDeploymentStep", "Placements", "Placements");

        if (placements is null)
        {
            return SiteDesignSteps.FeatureOff("Placements");
        }

        arguments.TryGetFirstString("shapeType", out var shapeType);

        return AgentToolResults.Json(new
        {
            placements = placements
                .Where(entry => string.IsNullOrWhiteSpace(shapeType) || string.Equals(entry.Key, shapeType.Trim(), StringComparison.OrdinalIgnoreCase))
                .OrderBy(entry => entry.Key, StringComparer.OrdinalIgnoreCase)
                .Select(entry => new { shapeType = entry.Key, rules = entry.Value?.DeepClone() })
                .ToList(),
        });
    }
}

/// <summary>
/// Creates or replaces the placement rules of one shape type through Orchard Core's <c>Placements</c> recipe step, in
/// the shape the Placements editor saves them (place, displayType, differentiator, contentType, contentPart, path...).
/// </summary>
public sealed class SavePlacementTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "savePlacement";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "shapeType": { "type": "string", "description": "The shape type, such as TitlePart." },
        "rules": { "type": "array", "items": { "type": "object" }, "description": "All the rules of the shape type, in the shape listPlacements returns: each has place (zone:position, or - to hide) and optional displayType, differentiator, contentType, contentPart, path, alternates and wrappers. Replaces every rule of the shape type." }
      },
      "required": ["shapeType", "rules"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Creates or replaces the placement rules of a shape type: where it goes (zone and position, or hidden) and on which content types, parts, display types or paths. Send every rule: rules left out are removed.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object> { ["Strict"] = false };

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var services = arguments.Services;

        if (!await AgentToolAuthorization.IsAuthorizedAsync(services, OrchardCorePermissions.ManagePlacements))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        arguments.TryGetFirstString("shapeType", out var shapeType);

        if (string.IsNullOrWhiteSpace(shapeType))
        {
            return "Nothing was saved: give the shape type.";
        }

        if (!AgentToolArguments.TryReadJsonArray(arguments, "rules", out var rules) || rules is null || rules.Count == 0)
        {
            return "Nothing was saved: rules must be the list of the shape type's rules, each with its place.";
        }

        for (var i = 0; i < rules.Count; i++)
        {
            if (rules[i] is not JsonObject rule || string.IsNullOrWhiteSpace(rule.FirstOrDefault(member => string.Equals(member.Key, "place", StringComparison.OrdinalIgnoreCase)).Value?.ToString()))
            {
                return $"Nothing was saved: rules[{i}] needs a place, such as Content:5 or - to hide the shape.";
            }
        }

        if (await SiteDesignSteps.ReadAsync(services, "PlacementsDeploymentStep", "Placements", "Placements") is null)
        {
            return SiteDesignSteps.FeatureOff("Placements");
        }

        IList<string> errors;

        try
        {
            errors = await RecipeStepRunner.RunAsync(services, "Placements", new JsonObject
            {
                ["name"] = "Placements",
                ["Placements"] = new JsonObject { [shapeType.Trim()] = rules.DeepClone() },
            });
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return $"Nothing was saved: the rules could not be read ({ex.Message}).";
        }

        if (errors.Count > 0)
        {
            return $"Nothing was saved: {string.Join(" ", errors)}";
        }

        return AgentToolResults.Json(new { saved = true, shapeType = shapeType.Trim(), ruleCount = rules.Count });
    }
}

/// <summary>
/// Creates or changes a Liquid shortcode template through Orchard Core's <c>ShortcodeTemplates</c> recipe step, which
/// sanitizes its usage text as the editor does.
/// </summary>
public sealed class SaveShortcodeTemplateTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "saveShortcodeTemplate";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "name": { "type": "string", "description": "The shortcode's name, as editors type it in brackets." },
        "content": { "type": "string", "description": "The Liquid the shortcode renders. Its arguments are Args.name, its inner text Content." },
        "hint": { "type": "string", "description": "The short hint the shortcode picker shows." },
        "usage": { "type": "string", "description": "How to use it, as HTML; it is sanitized." },
        "defaultValue": { "type": "string", "description": "The text the picker inserts." },
        "categories": { "type": "array", "items": { "type": "string" } }
      },
      "required": ["name"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Creates or changes a Liquid shortcode template: name, content, hint, usage, default value and categories. Values left out are kept.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object> { ["Strict"] = false };

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var services = arguments.Services;

        if (!await AgentToolAuthorization.IsAuthorizedAsync(services, ShortcodesPermissions.ManageShortcodeTemplates))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        if (!arguments.TryGetFirstString("name", out var name) || string.IsNullOrWhiteSpace(name) || name.Trim().Any(character => !char.IsLetterOrDigit(character) && character != '_'))
        {
            return "Nothing was saved: give the shortcode's name, letters, digits and underscores only.";
        }

        if (!AgentToolArguments.TryReadStrings(arguments, "categories", out var categories))
        {
            return "Nothing was saved: categories must be a list.";
        }

        var templates = await SiteDesignSteps.ReadAsync(services, "AllShortcodeTemplatesDeploymentStep", "ShortcodeTemplates", "ShortcodeTemplates");

        if (templates is null)
        {
            return SiteDesignSteps.FeatureOff("Shortcode Templates");
        }

        var existing = templates.FirstOrDefault(entry => string.Equals(entry.Key, name.Trim(), StringComparison.OrdinalIgnoreCase));
        var template = existing.Value?.DeepClone() as JsonObject ?? [];

        foreach (var (argument, property) in new[] { ("content", "Content"), ("hint", "Hint"), ("usage", "Usage"), ("defaultValue", "DefaultValue") })
        {
            if (arguments.TryGetFirstString(argument, true, out var value))
            {
                template[property] = value;
            }
        }

        if (categories is not null)
        {
            template["Categories"] = new JsonArray([.. categories.Select(category => (JsonNode)JsonValue.Create(category))]);
        }

        var content = SiteDesignSteps.Text(template, "Content");

        if (string.IsNullOrWhiteSpace(content))
        {
            return "Nothing was saved: a shortcode template needs its content.";
        }

        var liquid = services.GetService<global::OrchardCore.Liquid.ILiquidTemplateManager>();

        if (liquid is not null && !liquid.Validate(content, out var liquidErrors))
        {
            return $"Nothing was saved: the Liquid is not valid: {string.Join(" ", liquidErrors)}";
        }

        var key = existing.Key ?? name.Trim();
        var errors = await RecipeStepRunner.RunAsync(services, "ShortcodeTemplates", new JsonObject
        {
            ["name"] = "ShortcodeTemplates",
            ["ShortcodeTemplates"] = new JsonObject { [key] = template },
        });

        if (errors.Count > 0)
        {
            return $"Nothing was saved: {string.Join(" ", errors)}";
        }

        return AgentToolResults.Json(new { saved = true, created = existing.Value is null, name = key });
    }
}

/// <summary>
/// Lists the shapes a content item renders in a display type, their alternates, and which one a template override
/// renders, from <c>listShapeAlternates</c>'s names plus the item's own alternates and the site's template overrides.
/// </summary>
public sealed class InspectContentItemShapesTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "inspectContentItemShapes";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "contentItemId": { "type": "string", "description": "The content item." },
        "displayType": { "type": "string", "description": "Detail (the item's own page, the default), Summary or another display type." }
      },
      "required": ["contentItemId"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Lists the shapes a content item renders in a display type, their alternates, and which template override renders each (otherwise the theme's file).";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object> { ["Strict"] = false };

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var services = arguments.Services;

        if (!arguments.TryGetFirstString("contentItemId", out var contentItemId) || string.IsNullOrWhiteSpace(contentItemId))
        {
            return "Nothing was read: give the contentItemId.";
        }

        var item = await services.GetRequiredService<IContentManager>().GetAsync(contentItemId.Trim(), VersionOptions.Latest);

        // As the item's page: the caller must be able to view it.
        if (item is null || !await AgentToolAuthorization.IsAuthorizedAsync(services, CommonPermissions.ViewContent, item))
        {
            return item is null
                ? $"Nothing was read: there is no content item '{contentItemId.Trim()}'."
                : AIToolCallerAuthorization.NotAllowedMessage;
        }

        arguments.TryGetFirstString("displayType", out var displayType);
        displayType = string.IsNullOrWhiteSpace(displayType) ? "Detail" : displayType.Trim();

        var listed = await new ListShapeAlternatesTool().InvokeAsync(new AIFunctionArguments(new Dictionary<string, object>
        {
            ["contentType"] = item.ContentType,
            ["displayType"] = displayType,
        })
        {
            Services = services,
        }, cancellationToken);

        if (JsonNode.Parse(listed?.ToString() ?? "{}") is not JsonObject alternates || alternates["shapes"] is not JsonArray shapes)
        {
            return listed?.ToString();
        }

        // The overrides the caller may see; the last alternate with an override wins.
        var overrides = await AgentToolAuthorization.IsAuthorizedAsync(services, OrchardCorePermissions.ManageTemplates)
            ? (await SiteDesignSteps.ReadAsync(services, "AllTemplatesDeploymentStep", "Templates", "Templates"))?.Select(entry => entry.Key).ToHashSet(StringComparer.OrdinalIgnoreCase)
            : null;

        var described = new List<object>();

        foreach (var shape in shapes.OfType<JsonObject>())
        {
            var names = (shape["alternates"] as JsonArray ?? []).OfType<JsonObject>().Select(alternate => SiteDesignSteps.Text(alternate, "name")).Where(name => name is not null).ToList();
            var shapeType = SiteDesignSteps.Text(shape, "shape");

            if (string.Equals(SiteDesignSteps.Text(shape, "kind"), "contentItem", StringComparison.Ordinal))
            {
                // The item's own alternates, which listShapeAlternates only describes in its note.
                names.Add("Content__" + item.ContentItemId);
                names.Add("Content_" + displayType + "__" + item.ContentItemId);
            }

            var candidates = new List<string> { shapeType };
            candidates.AddRange(names);
            var renderedBy = overrides is null ? null : candidates.LastOrDefault(overrides.Contains);

            described.Add(new
            {
                kind = SiteDesignSteps.Text(shape, "kind"),
                shape = shapeType,
                alternates = names,
                templateOverride = renderedBy,
                renderedBy = renderedBy is not null ? $"the template '{renderedBy}'" : (overrides is null ? "unknown: you may not see the templates" : "the theme's file"),
            });
        }

        return AgentToolResults.Json(new
        {
            contentItemId = item.ContentItemId,
            contentType = item.ContentType,
            displayType,
            shapes = described,
        });
    }
}
