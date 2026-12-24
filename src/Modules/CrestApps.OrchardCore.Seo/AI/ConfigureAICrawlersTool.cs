using System.Text.Json;
using CrestApps.OrchardCore.Seo.AICrawlers;
using CrestApps.OrchardCore.Seo.Drivers;
using CrestApps.OrchardCore.Seo.Models;
using CrestApps.OrchardCore.Seo.ViewModels;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.Seo;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Seo.AI;

/// <summary>
/// Reads or changes what robots.txt tells AI crawlers, as the AI crawler cards on the Robots settings page do: a preset, the rule
/// of each kind of crawler, the rule of one crawler, the site's own crawlers and the content signals; and shows the
/// robots.txt the site serves.
/// </summary>
internal sealed class ConfigureAICrawlersTool : SeoAIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "configureAICrawlers";

    private const int MaxRobotsLength = 50_000;

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "preset": {
          "type": "string",
          "enum": ["allowSearchBlockTraining", "allowAll", "blockAll", "noRules"],
          "description": "Sets the rule of every kind of crawler at once and clears the rules of single crawlers. allowSearchBlockTraining lets AI search and assistants read the site and keeps it out of AI training."
        },
        "searchPolicy": {
          "type": "string",
          "enum": ["allow", "disallow", "noRule"],
          "description": "The rule of AI search crawlers, such as OAI-SearchBot and PerplexityBot."
        },
        "userFetchPolicy": {
          "type": "string",
          "enum": ["allow", "disallow", "noRule"],
          "description": "The rule of assistants that open a page for a person, such as ChatGPT-User."
        },
        "trainingPolicy": {
          "type": "string",
          "enum": ["allow", "disallow", "noRule"],
          "description": "The rule of crawlers that collect pages to train AI models, such as GPTBot and CCBot."
        },
        "useTokenPolicy": {
          "type": "string",
          "enum": ["allow", "disallow", "noRule"],
          "description": "The rule of the tokens that say whether pages may be used by AI products, such as Google-Extended."
        },
        "crawlerPolicies": {
          "type": "object",
          "additionalProperties": { "type": "string", "enum": ["allow", "disallow", "noRule"] },
          "description": "Rules for single crawlers by user agent, such as {\"GPTBot\": \"disallow\"}. noRule makes the crawler follow the rule of its kind again."
        },
        "addCustomCrawlers": {
          "type": "array",
          "items": {
            "type": "object",
            "properties": {
              "userAgent": { "type": "string" },
              "owner": { "type": "string" },
              "purpose": { "type": "string", "enum": ["search", "userFetch", "training", "useToken"] }
            },
            "required": ["userAgent", "purpose"]
          },
          "description": "AI crawlers the list does not know yet, which then follow the rule of their kind."
        },
        "removeCustomCrawlers": {
          "type": "array",
          "items": { "type": "string" },
          "description": "The user agents of custom crawlers to remove."
        },
        "writeContentSignals": {
          "type": "boolean",
          "description": "Whether robots.txt also writes a Content-Signal line that says whether pages may be used as AI input and for AI training."
        }
      },
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Reads or changes what robots.txt tells AI crawlers: a preset, the rule of each kind of crawler (AI search, assistant fetch, AI training, AI use tokens), rules for single crawlers, custom crawlers and content signals. Returns every crawler with the rule it gets and the robots.txt the site serves. Only the arguments given are changed; call it with no arguments to read.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override IReadOnlyCollection<string> ArgumentNames =>
    [
        "preset", "searchPolicy", "userFetchPolicy", "trainingPolicy", "useTokenPolicy", "crawlerPolicies",
        "addCustomCrawlers", "removeCustomCrawlers", "writeContentSignals",
    ];

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, CancellationToken cancellationToken)
    {
        var known = services.GetRequiredService<IOptions<AICrawlerOptions>>().Value.Crawlers;
        AICrawlerSettings settings;

        if (arguments.Count == 0)
        {
            settings = await services.GetRequiredService<ISiteService>().GetSettingsAsync<AICrawlerSettings>();
        }
        else
        {
            var preset = ReadText(arguments, "preset");
            AICrawlerPreset? parsedPreset = null;

            if (preset is not null)
            {
                if (!Enum.TryParse<AICrawlerPreset>(preset, ignoreCase: true, out var value) || value == AICrawlerPreset.Custom)
                {
                    return "Nothing was changed: preset must be allowSearchBlockTraining, allowAll, blockAll or noRules.";
                }

                parsedPreset = value;
            }

            if (!TryReadPolicy(arguments, "searchPolicy", out var searchPolicy, out var error) ||
                !TryReadPolicy(arguments, "userFetchPolicy", out var userFetchPolicy, out error) ||
                !TryReadPolicy(arguments, "trainingPolicy", out var trainingPolicy, out error) ||
                !TryReadPolicy(arguments, "useTokenPolicy", out var useTokenPolicy, out error) ||
                !TryReadCrawlers(arguments, out var added, out error) ||
                !TryReadCrawlerPolicies(arguments, out var crawlerPolicies, out error))
            {
                return error;
            }

            var current = await services.GetRequiredService<ISiteService>().GetSettingsAsync<AICrawlerSettings>();
            var removed = (ReadTexts(arguments, "removeCustomCrawlers") ?? []).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var custom = (current.CustomCrawlers ?? [])
                .Where(crawler => crawler is not null && !removed.Contains(crawler.UserAgent ?? string.Empty))
                .ToList();

            if (removed.FirstOrDefault(userAgent => !(current.CustomCrawlers ?? []).Any(crawler => string.Equals(crawler?.UserAgent, userAgent, StringComparison.OrdinalIgnoreCase))) is { } notCustom)
            {
                return $"Nothing was changed: '{notCustom}' is not a custom crawler. Only crawlers added to this site can be removed; give a known crawler the rule disallow instead.";
            }

            foreach (var crawler in added)
            {
                if (known.Concat(custom).Any(existing => string.Equals(existing.UserAgent, crawler.UserAgent, StringComparison.OrdinalIgnoreCase)))
                {
                    return $"Nothing was changed: the crawler '{crawler.UserAgent}' is already listed.";
                }

                custom.Add(crawler);
            }

            var listed = known.Concat(custom).Select(crawler => crawler.UserAgent).ToHashSet(StringComparer.OrdinalIgnoreCase);

            if (crawlerPolicies.Keys.FirstOrDefault(userAgent => !listed.Contains(userAgent)) is { } unknown)
            {
                return $"Nothing was changed: '{unknown}' is not a listed crawler. Add it with addCustomCrawlers first.";
            }

            settings = await UpdateSiteSettingsAsync<AICrawlerSettings>(services, settings =>
            {
                settings.CustomCrawlers = custom;

                // A preset sets every kind and, as in the settings editor, clears the rules of single crawlers.
                if (parsedPreset is { } value)
                {
                    AICrawlerSettingsDisplayDriver.ApplyPreset(settings, value);
                    settings.Overrides = new Dictionary<string, AICrawlerPolicy>(StringComparer.OrdinalIgnoreCase);
                }

                settings.SearchPolicy = searchPolicy ?? settings.SearchPolicy;
                settings.UserFetchPolicy = userFetchPolicy ?? settings.UserFetchPolicy;
                settings.TrainingPolicy = trainingPolicy ?? settings.TrainingPolicy;
                settings.UseTokenPolicy = useTokenPolicy ?? settings.UseTokenPolicy;
                settings.WriteContentSignals = ReadBoolean(arguments, "writeContentSignals") ?? settings.WriteContentSignals;

                var overrides = new Dictionary<string, AICrawlerPolicy>(settings.Overrides ?? [], StringComparer.OrdinalIgnoreCase);

                foreach (var (userAgent, policy) in crawlerPolicies)
                {
                    if (policy == AICrawlerPolicy.NoRule)
                    {
                        overrides.Remove(userAgent);
                    }
                    else
                    {
                        overrides[userAgent] = policy;
                    }
                }

                // The rules of removed crawlers go with them.
                settings.Overrides = overrides
                    .Where(pair => listed.Contains(pair.Key))
                    .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.OrdinalIgnoreCase);
            });
        }

        var robotsFile = await services.GetRequiredService<IRobotsFileService>().GetAsync();
        var robotsTxt = await robotsFile.ReadContentAsync(cancellationToken);

        return ToJson(new
        {
            saved = arguments.Count > 0,
            settings = new
            {
                settings.SearchPolicy,
                settings.UserFetchPolicy,
                settings.TrainingPolicy,
                settings.UseTokenPolicy,
                crawlerPolicies = settings.Overrides ?? [],
                customCrawlers = settings.CustomCrawlers ?? [],
                settings.WriteContentSignals,
            },
            crawlers = AICrawlerRobotsWriter.Combine(known, settings.CustomCrawlers)
                .Select(crawler => new
                {
                    userAgent = crawler.UserAgent,
                    owner = crawler.Owner,
                    purpose = crawler.Purpose,
                    rule = AICrawlerRobotsWriter.GetPolicy(settings, crawler),
                    custom = !known.Any(item => string.Equals(item.UserAgent, crawler.UserAgent, StringComparison.OrdinalIgnoreCase)),
                }),
            robotsTxt = new
            {
                fromStaticFile = robotsFile.IsStaticFile,
                content = robotsTxt.Length > MaxRobotsLength
                    ? robotsTxt[..MaxRobotsLength]
                    : robotsTxt,
            },
            message = robotsFile.IsStaticFile
                ? "The site serves a robots.txt file, so these settings do not reach crawlers until the file is removed."
                : null,
        });
    }

    private static bool TryReadPolicy(AIFunctionArguments arguments, string name, out AICrawlerPolicy? policy, out string error)
    {
        policy = null;
        error = null;

        var text = ReadText(arguments, name);

        if (text is null)
        {
            return true;
        }

        if (!TryParsePolicy(text, out var value))
        {
            error = $"Nothing was changed: {name} must be allow, disallow or noRule.";

            return false;
        }

        policy = value;

        return true;
    }

    private static bool TryParsePolicy(string text, out AICrawlerPolicy policy)
        => Enum.TryParse(text, ignoreCase: true, out policy) && Enum.IsDefined(policy);

    private static bool TryReadCrawlerPolicies(AIFunctionArguments arguments, out Dictionary<string, AICrawlerPolicy> policies, out string error)
    {
        policies = new Dictionary<string, AICrawlerPolicy>(StringComparer.OrdinalIgnoreCase);
        error = null;

        if (!arguments.TryGetValue("crawlerPolicies", out var value) || value is null)
        {
            return true;
        }

        var element = value is JsonElement json ? json : JsonSerializer.SerializeToElement(value);

        if (element.ValueKind != JsonValueKind.Object)
        {
            error = "Nothing was changed: crawlerPolicies must be an object such as {\"GPTBot\": \"disallow\"}.";

            return false;
        }

        foreach (var property in element.EnumerateObject())
        {
            if (property.Value.ValueKind != JsonValueKind.String || !TryParsePolicy(property.Value.GetString(), out var policy))
            {
                error = $"Nothing was changed: the rule of '{property.Name}' must be allow, disallow or noRule.";

                return false;
            }

            policies[property.Name.Trim()] = policy;
        }

        return true;
    }

    private static bool TryReadCrawlers(AIFunctionArguments arguments, out List<AICrawler> crawlers, out string error)
    {
        crawlers = [];
        error = null;

        if (!arguments.TryGetValue("addCustomCrawlers", out var value) || value is null)
        {
            return true;
        }

        var element = value is JsonElement json ? json : JsonSerializer.SerializeToElement(value);

        if (element.ValueKind != JsonValueKind.Array)
        {
            error = "Nothing was changed: addCustomCrawlers must be a list of {userAgent, owner, purpose}.";

            return false;
        }

        foreach (var item in element.EnumerateArray())
        {
            var userAgent = item.ValueKind == JsonValueKind.Object && item.TryGetProperty("userAgent", out var agent) && agent.ValueKind == JsonValueKind.String
                ? agent.GetString()?.Trim()
                : null;
            var purposeText = item.ValueKind == JsonValueKind.Object && item.TryGetProperty("purpose", out var purpose) && purpose.ValueKind == JsonValueKind.String
                ? purpose.GetString()
                : null;
            var owner = item.ValueKind == JsonValueKind.Object && item.TryGetProperty("owner", out var ownerValue) && ownerValue.ValueKind == JsonValueKind.String
                ? ownerValue.GetString()?.Trim()
                : null;

            if (!AICrawlerRobotsWriter.IsValidUserAgent(userAgent))
            {
                error = $"Nothing was changed: '{userAgent}' is not a user agent robots.txt can name: use letters, digits, dots, dashes and underscores.";

                return false;
            }

            if (!Enum.TryParse<AICrawlerPurpose>(purposeText, ignoreCase: true, out var parsed) || !Enum.IsDefined(parsed))
            {
                error = $"Nothing was changed: the purpose of '{userAgent}' must be search, userFetch, training or useToken.";

                return false;
            }

            if (crawlers.Any(crawler => string.Equals(crawler.UserAgent, userAgent, StringComparison.OrdinalIgnoreCase)))
            {
                error = $"Nothing was changed: the crawler '{userAgent}' is given twice.";

                return false;
            }

            crawlers.Add(new AICrawler { UserAgent = userAgent, Owner = owner, Purpose = parsed });
        }

        return true;
    }
}
