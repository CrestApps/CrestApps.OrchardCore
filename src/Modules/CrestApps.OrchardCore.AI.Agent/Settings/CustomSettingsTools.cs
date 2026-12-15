using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.AI.Extensions;
using CrestApps.OrchardCore.AI.Agent.Contents;
using CrestApps.OrchardCore.AI.Agent.DataLocalization;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.Localization.Data;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.AI.Agent.Settings;

/// <summary>
/// What the custom settings tools share: the custom settings types (content types with the CustomSettings stereotype),
/// the stored settings item, read as the Custom Settings module reads it from the site's properties, and the
/// permission of a type.
/// </summary>
internal static class CustomSettingsSupport
{
    public static async Task<List<ContentTypeDefinition>> GetTypesAsync(IServiceProvider services)
        => (await services.GetRequiredService<IContentDefinitionManager>().ListTypeDefinitionsAsync())
            .Where(type => type.StereotypeEquals(SiteSettingsEditor.CustomSettingsStereotype))
            .ToList();

    public static async Task<ContentItem> GetSettingsAsync(IServiceProvider services, ISite site, ContentTypeDefinition type)
    {
        var contentManager = services.GetRequiredService<IContentManager>();

        if (site.Properties.TryGetPropertyValue(type.Name, out var stored) && stored is not null)
        {
            var existing = JNode.ToObject<ContentItem>(stored);
            var item = await contentManager.NewAsync(existing.ContentType);
            item.Merge(existing);

            return item;
        }

        return await contentManager.NewAsync(type.Name);
    }

    public static async Task<(ContentTypeDefinition Type, string Error)> FindTypeAsync(IServiceProvider services, string name)
    {
        var types = await GetTypesAsync(services);
        var type = string.IsNullOrWhiteSpace(name)
            ? null
            : types.FirstOrDefault(candidate => string.Equals(candidate.Name, name.Trim(), StringComparison.OrdinalIgnoreCase));

        if (type is not null)
        {
            return (type, null);
        }

        return (null, types.Count == 0
            ? "this site has no custom settings (a content type with the CustomSettings stereotype)."
            : $"there is no custom settings group '{name}'. The groups are: {string.Join(", ", types.Select(candidate => candidate.Name))}.");
    }
}

/// <summary>
/// Reads one custom settings group (a CustomSettings content type) with its parts and fields, as the settings page
/// shows it, for a caller who may manage that group.
/// </summary>
public sealed class GetCustomSettingsTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "getCustomSettings";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "settingsType": { "type": "string", "description": "The technical name of the custom settings group. Leave it out to list the groups you can manage." }
      },
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Reads one custom settings group (a CustomSettings content type) with its parts and fields; without settingsType it lists the groups you can manage.";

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

        if (AgentToolAuthorization.GetCaller(services) is null)
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        if (!arguments.TryGetFirstString("settingsType", out var settingsType) || string.IsNullOrWhiteSpace(settingsType))
        {
            var groups = new List<object>();

            foreach (var type in await CustomSettingsSupport.GetTypesAsync(services))
            {
                if (await AgentToolAuthorization.IsAuthorizedAsync(services, OrchardCorePermissions.CreateManageCustomSettings(type.Name)))
                {
                    groups.Add(new { settingsType = type.Name, displayName = type.DisplayName });
                }
            }

            return AgentToolResults.Json(new { groups, note = groups.Count == 0 ? "There is no custom settings group you can manage." : null });
        }

        var (definition, error) = await CustomSettingsSupport.FindTypeAsync(services, settingsType);

        if (error is not null)
        {
            return $"Nothing was read: {error}";
        }

        // As the settings page: the permission of the settings type.
        if (!await AgentToolAuthorization.IsAuthorizedAsync(services, OrchardCorePermissions.CreateManageCustomSettings(definition.Name)))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        var item = await CustomSettingsSupport.GetSettingsAsync(services, await services.GetRequiredService<ISiteService>().GetSiteSettingsAsync(), definition);

        return AgentToolResults.Json(new
        {
            settingsType = definition.Name,
            displayName = definition.DisplayName,
            parts = Users.UserToolProjection.GetParts((JsonObject)JObject.FromObject(item)),
            note = "Change them with saveCustomSettings, sending only the parts and fields to change; getContentItemSchema shows the fields of the type.",
        });
    }
}

/// <summary>
/// Changes a custom settings group's fields, as its settings page does: the group's settings item is merged with the
/// given parts, checked by the content handlers, and stored in the site's properties under the type name, the way the
/// Custom Settings module's driver stores it.
/// </summary>
public sealed class SaveCustomSettingsTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "saveCustomSettings";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "settingsType": { "type": "string", "description": "The technical name of the custom settings group, from getCustomSettings." },
        "settings": { "type": "object", "description": "The parts and fields to change, keyed by part name and then by field, in the shape getCustomSettings returns them, for example {\"SiteBanner\":{\"Message\":{\"Text\":\"Closed Monday\"}}}. Parts and fields left out keep their values." }
      },
      "required": ["settingsType", "settings"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Changes a custom settings group's fields: send only the parts and fields to change, in the shape getCustomSettings returns them.";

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

        if (AgentToolAuthorization.GetCaller(services) is null)
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        arguments.TryGetFirstString("settingsType", out var settingsType);

        if (!AgentToolArguments.TryReadJsonObject(arguments, "settings", out var settings) || settings is null || settings.Count == 0)
        {
            return "Nothing was saved: settings must be an object of the parts and fields to change, as getCustomSettings returns them.";
        }

        var (definition, error) = await CustomSettingsSupport.FindTypeAsync(services, settingsType);

        if (error is not null)
        {
            return $"Nothing was saved: {error}";
        }

        if (!await AgentToolAuthorization.IsAuthorizedAsync(services, OrchardCorePermissions.CreateManageCustomSettings(definition.Name)))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        var preparation = services.GetService<ContentItemPreparationService>();

        if (preparation is null)
        {
            return "Nothing was saved: the content tools that read the settings' parts are off on this site (they need the Contents feature).";
        }

        var siteService = services.GetRequiredService<ISiteService>();
        var site = await siteService.LoadSiteSettingsAsync();
        var item = await CustomSettingsSupport.GetSettingsAsync(services, site, definition);
        var problem = ContentPartsGuard.FindProblem(definition, settings, item);

        if (problem is not null)
        {
            return $"Nothing was saved: {problem}";
        }

        var payload = new JsonObject { [nameof(ContentItem.ContentType)] = definition.Name };

        foreach (var part in settings)
        {
            payload[part.Key] = part.Value?.DeepClone();
        }

        item = await preparation.PrepareAsync(definition, payload, item, cancellationToken);

        if (await ContentPartsGuard.IsContentRefusedAsync(services, item))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        var validation = await services.GetRequiredService<IContentManager>().ValidateAsync(item);

        if (!validation.Succeeded)
        {
            return $"Nothing was saved: {string.Join(" ", validation.Errors.Select(validationError => validationError.ErrorMessage))}".TrimEnd();
        }

        var stored = JObject.FromObject(item);
        site.Properties[definition.Name] = stored;

        await siteService.UpdateSiteSettingsAsync(site);

        return AgentToolResults.Json(new
        {
            saved = true,
            settingsType = definition.Name,
            parts = Users.UserToolProjection.GetParts((JsonObject)stored),
        });
    }
}

/// <summary>
/// Shows how much of each culture's dynamic strings (content type names, permission names and the other strings the
/// site stores) is translated, overall and by context, as the Dynamic Translations page counts them.
/// </summary>
public sealed class GetTranslationStatisticsTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "getTranslationStatistics";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "culture": { "type": "string", "description": "Only this culture, with its numbers by context. Leave it out for every supported culture." }
      },
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Shows how much of each culture's dynamic strings is translated, overall and by context (content types, permissions and the rest).";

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

        if (!await AgentToolAuthorization.IsAuthorizedAsync(services, DataLocalizationPermissions.ViewDynamicTranslations))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        var resourceManager = services.GetService<DataResourceManager>();

        if (resourceManager is null)
        {
            return "Nothing was counted: the Data Localization feature is off on this site.";
        }

        var supported = await DynamicTranslationToolSupport.GetSupportedCulturesAsync(services);
        arguments.TryGetFirstString("culture", out var culture);
        var only = string.IsNullOrWhiteSpace(culture) ? null : DynamicTranslationToolSupport.FindCulture(supported, culture);

        if (!string.IsNullOrWhiteSpace(culture) && only is null)
        {
            return $"Nothing was counted: '{culture.Trim()}' is not a supported culture ({string.Join(", ", supported)}).";
        }

        var descriptors = await DynamicTranslationToolSupport.GetDescriptorsAsync(services);

        var cultures = (only is null ? supported : [only]).Select(name =>
        {
            var cultureInfo = CultureInfo.GetCultureInfo(name);
            var translated = descriptors
                .Where(descriptor => DynamicTranslationToolSupport.GetTranslation(resourceManager, descriptor, cultureInfo) is not null)
                .ToHashSet();

            return new
            {
                culture = name,
                displayName = DynamicTranslationToolSupport.GetDisplayName(name),
                translated = translated.Count,
                total = descriptors.Count,
                percent = descriptors.Count == 0 ? 100 : Math.Round(translated.Count * 100.0 / descriptors.Count, 1),
                contexts = only is null
                    ? null
                    : descriptors
                        .GroupBy(descriptor => descriptor.Context ?? string.Empty)
                        .OrderBy(group => group.Key, StringComparer.OrdinalIgnoreCase)
                        .Select(group => new { context = group.Key, translated = group.Count(translated.Contains), total = group.Count() })
                        .ToList(),
            };
        }).ToList();

        return AgentToolResults.Json(new { cultures });
    }
}
