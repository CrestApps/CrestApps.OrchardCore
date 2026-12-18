using System.Text.Json;
using CrestApps.OrchardCore.Seo.Models;
using CrestApps.OrchardCore.Seo.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Seo.AI;

/// <summary>
/// Reads or changes the IndexNow settings, as the 'IndexNow' tab of the Advanced SEO settings does.
/// </summary>
internal sealed class ConfigureIndexNowTool : SeoAIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "configureIndexNow";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "enabled": {
          "type": "boolean",
          "description": "Whether published, changed and removed pages are sent to IndexNow search engines, such as Bing and Yandex."
        },
        "endpoint": {
          "type": "string",
          "description": "The HTTPS address the URLs are sent to. The default, https://api.indexnow.org/indexnow, shares them with every IndexNow search engine."
        },
        "newKey": {
          "type": "boolean",
          "description": "Make a new key, the proof that the site owns its URLs. Search engines read it at /{key}.txt."
        }
      },
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Reads or changes the IndexNow settings: whether changed pages are sent to IndexNow search engines, the endpoint, and the key. Only the arguments given are changed; call it with no arguments to read. Turning it on makes a key when there is none.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override IReadOnlyCollection<string> ArgumentNames => ["enabled", "endpoint", "newKey"];

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, CancellationToken cancellationToken)
    {
        IndexNowSettings settings;

        if (arguments.Count == 0)
        {
            settings = await services.GetRequiredService<ISiteService>().GetSettingsAsync<IndexNowSettings>();
        }
        else
        {
            var endpoint = ReadText(arguments, "endpoint");

            if (endpoint is not null && !IndexNowSettings.IsValidEndpoint(endpoint))
            {
                return $"Nothing was changed: the endpoint must be an HTTPS address without a query, such as {IndexNowSettings.DefaultEndpoint}.";
            }

            var enabled = ReadBoolean(arguments, "enabled");
            var newKey = ReadBoolean(arguments, "newKey") == true;

            settings = await UpdateSiteSettingsAsync<IndexNowSettings>(services, settings =>
            {
                settings.Enabled = enabled ?? settings.Enabled;

                if (endpoint is not null)
                {
                    settings.Endpoint = endpoint;
                }
                else if (string.IsNullOrEmpty(settings.Endpoint))
                {
                    settings.Endpoint = IndexNowSettings.DefaultEndpoint;
                }

                if (newKey || (settings.Enabled && !IndexNowSettings.IsValidKey(settings.Key)))
                {
                    settings.Key = IndexNowSettings.NewKey();
                }
            });
        }

        var baseUrl = await services.GetRequiredService<ContentItemUrlResolver>().GetBaseUrlAsync();
        var isPublic = Uri.TryCreate(baseUrl, UriKind.Absolute, out var site) && !site.IsLoopback;

        return ToJson(new
        {
            saved = arguments.Count > 0,
            settings.Enabled,
            settings.Endpoint,
            settings.Key,
            keyFileUrl = string.IsNullOrEmpty(settings.Key) || string.IsNullOrEmpty(baseUrl) ? null : $"{baseUrl.TrimEnd('/')}/{settings.Key}.txt",
            knownEndpoints = IndexNowSettings.KnownEndpoints,
            message = settings.Enabled && !isPublic
                ? "The site has no public base URL (Settings > General), so nothing is sent: search engines could not read the key file."
                : null,
        });
    }
}
