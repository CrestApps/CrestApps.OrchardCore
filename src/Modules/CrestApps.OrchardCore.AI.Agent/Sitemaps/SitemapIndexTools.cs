using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.AI.Extensions;
using CrestApps.OrchardCore.AI.Agent.SiteDesign;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.Sitemaps;
using OrchardCore.Sitemaps.Cache;
using OrchardCore.Sitemaps.Services;

// "Name" and "Description" here are recipe step JSON property names, not this tool's own Name and Description.
#pragma warning disable CA1507

namespace CrestApps.OrchardCore.AI.Agent.Sitemaps;

/// <summary>
/// Creates a sitemap index or changes which sitemaps it contains, through Orchard Core's <c>Sitemaps</c> deployment
/// and recipe steps: the index type lives in the Sitemaps module, which this module doesn't reference (issue 1412, O15).
/// The path is checked the way the Sitemap Indexes page checks it.
/// </summary>
public sealed class SaveSitemapIndexTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "saveSitemapIndex";

    private const string IndexType = "SitemapIndex";

    private const string IndexSourceType = "SitemapIndexSource";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "sitemapId": { "type": "string", "description": "The index to change, from listSitemaps. Leave it out to create one." },
        "name": { "type": "string", "description": "The index's name. Required for a new index." },
        "path": { "type": "string", "description": "The index's path, ending in .xml. A new index gets one from its name when left out." },
        "enabled": { "type": "boolean" },
        "containedSitemapIds": { "type": "array", "items": { "type": "string" }, "description": "The ids of the sitemaps the index lists, from listSitemaps. Replaces the list." }
      },
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Creates a sitemap index, or changes its name, path, enabled state and which sitemaps it contains.";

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

        if (!await AgentToolAuthorization.IsAuthorizedAsync(services, SitemapsPermissions.ManageSitemaps))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        if (!AgentToolArguments.TryReadStrings(arguments, "containedSitemapIds", out var containedIds))
        {
            return "Nothing was saved: containedSitemapIds must be a list.";
        }

        var steps = await DeploymentPlanRunner.RunStepAsync(services, "AllSitemapsDeploymentStep");
        var sitemaps = steps?
            .FirstOrDefault(step => string.Equals(step["name"]?.GetValue<string>(), "Sitemaps", StringComparison.OrdinalIgnoreCase))?["data"] as JsonArray;

        if (sitemaps is null)
        {
            return SiteDesignSteps.FeatureOff("Sitemaps");
        }

        arguments.TryGetFirstString("sitemapId", out var sitemapId);
        arguments.TryGetFirstString("name", out var name);
        arguments.TryGetFirstString("path", out var path);

        var all = sitemaps.OfType<JsonObject>().ToList();
        JsonObject index;
        var isNew = string.IsNullOrWhiteSpace(sitemapId);

        if (isNew)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return "Nothing was saved: a new sitemap index needs a name.";
            }

            index = new JsonObject
            {
                ["$type"] = IndexType,
                ["SitemapId"] = services.GetRequiredService<ISitemapIdGenerator>().GenerateUniqueId(),
                ["Enabled"] = true,
                ["SitemapSources"] = new JsonArray(new JsonObject
                {
                    ["$type"] = IndexSourceType,
                    ["Id"] = services.GetRequiredService<ISitemapIdGenerator>().GenerateUniqueId(),
                    ["ContainedSitemapIds"] = new JsonArray(),
                }),
            };
        }
        else
        {
            index = all.FirstOrDefault(sitemap => string.Equals(SiteDesignSteps.Text(sitemap, "SitemapId"), sitemapId.Trim(), StringComparison.Ordinal))?.DeepClone() as JsonObject;

            if (index is null)
            {
                return $"Nothing was saved: there is no sitemap with the id '{sitemapId.Trim()}'. Use listSitemaps to find it.";
            }

            if (!string.Equals(SiteDesignSteps.Text(index, "$type"), IndexType, StringComparison.Ordinal))
            {
                return "Nothing was saved: this is a sitemap, not a sitemap index; change it with saveSitemap.";
            }
        }

        if (!string.IsNullOrWhiteSpace(name))
        {
            index["Name"] = name.Trim();
        }

        if (arguments.TryGetFirst<bool>("enabled", out var enabled))
        {
            index["Enabled"] = enabled;
        }

        var helper = services.GetRequiredService<ISitemapHelperService>();

        if (isNew && string.IsNullOrWhiteSpace(path))
        {
            path = helper.GetSitemapSlug(name.Trim());
        }

        if (!string.IsNullOrWhiteSpace(path))
        {
            var updater = new NullModelUpdater();

            await helper.ValidatePathAsync(path.Trim(), updater, isNew ? null : SiteDesignSteps.Text(index, "SitemapId"));

            if (!updater.ModelState.IsValid)
            {
                return $"Nothing was saved: the path '{path.Trim()}' cannot be used. {string.Join(" ", updater.ModelState.Values.SelectMany(entry => entry.Errors).Select(error => error.ErrorMessage))}";
            }

            index["Path"] = path.Trim();
        }

        if (containedIds is not null)
        {
            var known = all
                .Where(sitemap => !string.Equals(SiteDesignSteps.Text(sitemap, "$type"), IndexType, StringComparison.Ordinal))
                .Select(sitemap => SiteDesignSteps.Text(sitemap, "SitemapId"))
                .ToHashSet(StringComparer.Ordinal);
            var unknown = containedIds.Where(id => !known.Contains(id)).ToList();

            if (unknown.Count > 0)
            {
                return $"Nothing was saved: {string.Join(", ", unknown.Select(id => $"'{id}'"))} {(unknown.Count == 1 ? "is not the id of a sitemap" : "are not ids of sitemaps")}; an index lists sitemaps, not other indexes. Use listSitemaps to find them.";
            }

            var source = (index["SitemapSources"] as JsonArray)?.OfType<JsonObject>()
                .FirstOrDefault(candidate => string.Equals(SiteDesignSteps.Text(candidate, "$type"), IndexSourceType, StringComparison.Ordinal));

            if (source is null)
            {
                return "Nothing was saved: the index has no list of sitemaps to change; change it on the Sitemap Indexes page.";
            }

            source["ContainedSitemapIds"] = new JsonArray([.. containedIds.Distinct(StringComparer.Ordinal).Select(id => (JsonNode)JsonValue.Create(id))]);
        }

        IList<string> errors;

        try
        {
            errors = await RecipeStepRunner.RunAsync(services, "Sitemaps", new JsonObject
            {
                ["name"] = "Sitemaps",
                ["data"] = new JsonArray(index),
            });
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return $"Nothing was saved: the sitemap index could not be read ({ex.Message}).";
        }

        if (errors.Count > 0)
        {
            return $"Nothing was saved: {string.Join(" ", errors)}";
        }

        return AgentToolResults.Json(new
        {
            saved = true,
            created = isNew,
            sitemapId = SiteDesignSteps.Text(index, "SitemapId"),
            name = SiteDesignSteps.Text(index, "Name"),
            path = SiteDesignSteps.Text(index, "Path"),
            containedSitemapIds = containedIds,
        });
    }
}

/// <summary>
/// Clears one or every cached sitemap file, as the Sitemaps Cache admin page does; they are built again when next asked for.
/// </summary>
public sealed class PurgeSitemapCacheTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "purgeSitemapCache";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "cacheFileName": { "type": "string", "description": "The one cached file to clear. Leave it out to clear them all; without either, the cached files are listed." },
        "all": { "type": "boolean", "description": "true clears every cached sitemap file." }
      },
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Lists the cached sitemap files, or clears one or all of them; they are built again when next asked for.";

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

        if (!await AgentToolAuthorization.IsAuthorizedAsync(services, SitemapsPermissions.ManageSitemaps))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        var cache = services.GetService<ISitemapCacheProvider>();

        if (cache is null)
        {
            return "Nothing was purged: the Sitemaps feature keeps no cache on this site.";
        }

        arguments.TryGetFirstString("cacheFileName", out var cacheFileName);
        var all = arguments.TryGetFirst<bool>("all", out var purgeAll) && purgeAll;
        var cached = (await cache.ListAsync()).ToList();

        if (!all && string.IsNullOrWhiteSpace(cacheFileName))
        {
            return AgentToolResults.Json(new { cachedFiles = cached, note = "Give cacheFileName to clear one file, or all to clear every one." });
        }

        if (all)
        {
            var allPurged = await cache.PurgeAllAsync();

            return AgentToolResults.Json(new { purged = cached.Count, withErrors = allPurged ? (bool?)null : true });
        }

        var name = cached.FirstOrDefault(file => string.Equals(file, cacheFileName.Trim(), StringComparison.OrdinalIgnoreCase));

        if (name is null)
        {
            return $"Nothing was purged: there is no cached sitemap file '{cacheFileName.Trim()}'. The cached files are: {(cached.Count == 0 ? "none" : string.Join(", ", cached))}.";
        }

        var purged = await cache.PurgeAsync(name);

        return AgentToolResults.Json(new { purged = 1, file = name, withErrors = purged ? (bool?)null : true });
    }
}
