using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.AI.Extensions;
using CrestApps.OrchardCore.AI.Agent.SiteDesign;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.Environment.Shell;
using OrchardCore.Media;

namespace CrestApps.OrchardCore.AI.Agent.Media;

/// <summary>
/// Lists the media profiles (resize presets) through Orchard Core's media profiles deployment step: the profiles live
/// in the Media module, which this module doesn't reference (issue 1412, O14).
/// </summary>
public sealed class ListMediaProfilesTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "listMediaProfiles";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>("""{"type":"object","properties":{},"additionalProperties":false}""");

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Lists the media profiles (resize presets): width, height, mode, format, quality and background color.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object> { ["Strict"] = false };

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        if (!await AgentToolAuthorization.IsAuthorizedAsync(arguments.Services, MediaPermissions.ManageMediaProfiles))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        var profiles = await SiteDesignSteps.ReadAsync(arguments.Services, "AllMediaProfilesDeploymentStep", "MediaProfiles", "MediaProfiles");

        if (profiles is null)
        {
            return SiteDesignSteps.FeatureOff("Media");
        }

        return AgentToolResults.Json(new
        {
            profiles = profiles
                .OrderBy(entry => entry.Key, StringComparer.OrdinalIgnoreCase)
                .Select(entry => new { name = entry.Key, settings = entry.Value?.DeepClone() })
                .ToList(),
            note = "A media field or a Liquid filter asks for an image resized with a profile by its name.",
        });
    }
}

/// <summary>
/// Creates or changes a media profile through Orchard Core's <c>MediaProfiles</c> recipe step, with the values the
/// media profile editor offers.
/// </summary>
public sealed class SaveMediaProfileTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "saveMediaProfile";

    private static readonly string[] _modes = ["Crop", "Pad", "BoxPad", "Max", "Min", "Stretch"];

    private static readonly string[] _formats = ["Undefined", "Bmp", "Gif", "Jpg", "Png", "Tga", "WebP"];

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "name": { "type": "string", "description": "The profile's name. A name no profile has creates one." },
        "hint": { "type": "string" },
        "width": { "type": "integer", "description": "The width in pixels; 0 keeps the ratio." },
        "height": { "type": "integer", "description": "The height in pixels; 0 keeps the ratio." },
        "mode": { "type": "string", "enum": ["Crop", "Pad", "BoxPad", "Max", "Min", "Stretch"] },
        "format": { "type": "string", "enum": ["Undefined", "Bmp", "Gif", "Jpg", "Png", "Tga", "WebP"], "description": "Undefined keeps the original format." },
        "quality": { "type": "integer", "description": "From 0 to 100, for formats that compress." },
        "backgroundColor": { "type": "string", "description": "The color padding uses, such as #ffffff." },
        "autoOrient": { "type": "boolean" }
      },
      "required": ["name"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Creates or changes a media profile (resize preset): width, height, mode, format, quality and background color. Values left out are kept.";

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

        if (!await AgentToolAuthorization.IsAuthorizedAsync(services, MediaPermissions.ManageMediaProfiles))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        if (!arguments.TryGetFirstString("name", out var name) || string.IsNullOrWhiteSpace(name))
        {
            return "Nothing was saved: give the profile's name.";
        }

        var profiles = await SiteDesignSteps.ReadAsync(services, "AllMediaProfilesDeploymentStep", "MediaProfiles", "MediaProfiles");

        if (profiles is null)
        {
            return SiteDesignSteps.FeatureOff("Media");
        }

        var existing = profiles.FirstOrDefault(entry => string.Equals(entry.Key, name.Trim(), StringComparison.OrdinalIgnoreCase));
        var profile = existing.Value?.DeepClone() as JsonObject ?? new JsonObject { ["Mode"] = "Max", ["Format"] = "Undefined", ["Quality"] = 100, ["AutoOrient"] = true };
        var problems = new List<string>();

        if (arguments.TryGetFirstString("hint", true, out var hint))
        {
            profile["Hint"] = hint;
        }

        foreach (var (argument, property, minimum, maximum) in new[] { ("width", "Width", 0, 10000), ("height", "Height", 0, 10000), ("quality", "Quality", 0, 100) })
        {
            if (arguments.TryGetFirstString(argument, out var text) && !string.IsNullOrWhiteSpace(text))
            {
                if (!int.TryParse(text, out var number) || number < minimum || number > maximum)
                {
                    problems.Add($"{argument} must be a whole number from {minimum} to {maximum}.");
                }
                else
                {
                    profile[property] = number;
                }
            }
        }

        if (arguments.TryGetFirstString("mode", out var mode) && !string.IsNullOrWhiteSpace(mode))
        {
            var match = _modes.FirstOrDefault(candidate => string.Equals(candidate, mode.Trim(), StringComparison.OrdinalIgnoreCase));

            if (match is null)
            {
                problems.Add($"mode must be one of {string.Join(", ", _modes)}.");
            }
            else
            {
                profile["Mode"] = match;
            }
        }

        if (arguments.TryGetFirstString("format", out var format) && !string.IsNullOrWhiteSpace(format))
        {
            var match = _formats.FirstOrDefault(candidate => string.Equals(candidate, format.Trim(), StringComparison.OrdinalIgnoreCase));

            if (match is null)
            {
                problems.Add($"format must be one of {string.Join(", ", _formats)}.");
            }
            else
            {
                profile["Format"] = match;
            }
        }

        if (arguments.TryGetFirstString("backgroundColor", true, out var backgroundColor))
        {
            profile["BackgroundColor"] = backgroundColor;
        }

        if (arguments.TryGetFirst<bool>("autoOrient", out var autoOrient))
        {
            profile["AutoOrient"] = autoOrient;
        }

        if (problems.Count > 0)
        {
            return $"Nothing was saved: {string.Join(" ", problems)}";
        }

        var key = existing.Key ?? name.Trim();
        IList<string> errors;

        try
        {
            errors = await RecipeStepRunner.RunAsync(services, "MediaProfiles", new JsonObject
            {
                ["name"] = "MediaProfiles",
                ["MediaProfiles"] = new JsonObject { [key] = profile },
            });
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return $"Nothing was saved: the profile was not valid ({ex.Message}).";
        }

        if (errors.Count > 0)
        {
            return $"Nothing was saved: {string.Join(" ", errors)}";
        }

        return AgentToolResults.Json(new { saved = true, created = existing.Value is null, name = key, settings = profile });
    }
}

/// <summary>
/// Shows how the site stores media: the allowed file types, the largest upload, the browser cache and the store
/// (file system, Azure Blob Storage or Amazon S3). It never reads the Azure connection string or the S3 credentials.
/// </summary>
public sealed class GetMediaStorageOptionsTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "getMediaStorageOptions";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>("""{"type":"object","properties":{},"additionalProperties":false}""");

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Shows the allowed file types, the largest upload, the cache settings and where media is stored (file system, Azure or S3). It never returns connection strings or credentials.";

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

        if (!await AgentToolAuthorization.IsAuthorizedAsync(services, MediaPermissions.ViewMediaOptions))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        var options = services.GetService<IOptions<MediaOptions>>()?.Value;

        if (options is null)
        {
            return "Nothing was read: the Media feature is off on this site.";
        }

        var enabled = (await services.GetRequiredService<IShellFeaturesManager>().GetEnabledFeaturesAsync())
            .Select(feature => feature.Id)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var storage = enabled.Any(id => id.StartsWith("OrchardCore.Media.Azure", StringComparison.OrdinalIgnoreCase))
            ? "Azure Blob Storage"
            : enabled.Any(id => id.StartsWith("OrchardCore.Media.AmazonS3", StringComparison.OrdinalIgnoreCase))
                ? "Amazon S3"
                : "the site's file system";

        return AgentToolResults.Json(new
        {
            storage,
            assetsPath = options.AssetsRequestPath.Value,
            cdnBaseUrl = string.IsNullOrEmpty(options.CdnBaseUrl) ? null : options.CdnBaseUrl,
            allowedFileExtensions = options.AllowedFileExtensions?.Order(StringComparer.OrdinalIgnoreCase).ToArray(),
            restrictedFileExtensions = options.RestrictedFileExtensions?.Count > 0 ? options.RestrictedFileExtensions.Order(StringComparer.OrdinalIgnoreCase).ToArray() : null,
            maxFileSizeBytes = options.MaxFileSize,
            supportedSizes = options.SupportedSizes,
            maxBrowserCacheDays = options.MaxBrowserCacheDays,
            maxCacheDays = options.MaxCacheDays,
            note = "These come from the site's configuration (appsettings), not from a settings page; a person changes them there.",
        });
    }
}

/// <summary>
/// Clears the local cache of media files a remote media store (Azure or S3) keeps, as the Media Cache admin page's
/// Purge does; the files are fetched again on demand.
/// </summary>
public sealed class PurgeMediaCacheTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "purgeMediaCache";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>("""{"type":"object","properties":{},"additionalProperties":false}""");

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Clears the local cache of media files kept from a remote media store (Azure or S3); they are fetched again on demand.";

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

        if (!await AgentToolAuthorization.IsAuthorizedAsync(services, MediaPermissions.ManageAssetCache))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        var cache = services.GetService<IMediaFileStoreCache>();

        if (cache is null)
        {
            return "Nothing was purged: this site keeps no media cache; media is not stored in Azure or S3 with the asset cache on.";
        }

        // The page reads a false answer as purged without errors.
        var hadErrors = await cache.PurgeAsync();

        return AgentToolResults.Json(new
        {
            purged = true,
            withErrors = hadErrors ? true : (bool?)null,
            note = "The cached files are fetched again from the media store when they are next asked for.",
        });
    }
}
