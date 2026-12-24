using System.Text.Json;
using CrestApps.OrchardCore.Seo.Endpoints;
using CrestApps.OrchardCore.Seo.LlmsTxt;
using CrestApps.OrchardCore.Seo.Models;
using CrestApps.OrchardCore.Seo.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.Environment.Cache;
using OrchardCore.Modules.FileProviders;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Seo.AI;

/// <summary>
/// Reads or changes the llms.txt settings, as the 'llms.txt' tab of the Advanced SEO settings does, and can preview the
/// files the site serves.
/// </summary>
internal sealed class ConfigureLlmsTxtTool : SeoAIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "configureLlmsTxt";

    internal const int MaximumPreviewLength = 20_000;

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "enabled": {
          "type": "boolean",
          "description": "Whether the site serves /llms.txt."
        },
        "fullEnabled": {
          "type": "boolean",
          "description": "Whether the site also serves /llms-full.txt, with the Markdown of each listed page."
        },
        "markdownPagesEnabled": {
          "type": "boolean",
          "description": "Whether each page has a Markdown copy at its address followed by .md."
        },
        "advertiseMarkdown": {
          "type": "boolean",
          "description": "Whether pages link to their Markdown copy in their head."
        },
        "title": {
          "type": "string",
          "description": "The title of llms.txt. An empty string uses the site name."
        },
        "summary": {
          "type": "string",
          "description": "One or two sentences that say what the site is about, shown first in llms.txt."
        },
        "details": {
          "type": "string",
          "description": "More about the site, in Markdown paragraphs."
        },
        "keyLinksTitle": {
          "type": "string",
          "description": "The heading of the key links section."
        },
        "keyLinks": {
          "type": "string",
          "description": "The key links, one per line, written as [Title](/path) or [Title](/path): notes."
        },
        "contentTypes": {
          "type": "array",
          "items": { "type": "string" },
          "description": "The technical names of the content types whose pages are listed. Replaces the current list."
        },
        "optionalContentTypes": {
          "type": "array",
          "items": { "type": "string" },
          "description": "The content types listed in the Optional section, which AI agents may skip. Replaces the current list."
        },
        "itemsPerType": {
          "type": "integer",
          "description": "The most pages listed for each content type, 1 to 500."
        },
        "fullMaxItems": {
          "type": "integer",
          "description": "The most pages written in full to llms-full.txt, 1 to 5000."
        },
        "fullMaxKilobytes": {
          "type": "integer",
          "description": "The largest size of llms-full.txt in kilobytes, 16 to 20480."
        },
        "cacheMinutes": {
          "type": "integer",
          "description": "How long the files are kept before they are built again, 1 to 1440 minutes."
        },
        "preview": {
          "type": "string",
          "enum": ["llms.txt", "llms-full.txt"],
          "description": "Return the file as the saved settings build it, after any change."
        }
      },
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Reads or changes the llms.txt settings: whether the site serves /llms.txt, /llms-full.txt and Markdown copies of pages, the site summary and key links, and which content types are listed. Only the arguments given are changed; call it with no arguments to read the settings. Set preview to see the file the site serves.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override IReadOnlyCollection<string> ArgumentNames =>
    [
        "enabled", "fullEnabled", "markdownPagesEnabled", "advertiseMarkdown", "title", "summary", "details", "keyLinksTitle",
        "keyLinks", "contentTypes", "optionalContentTypes", "itemsPerType", "fullMaxItems", "fullMaxKilobytes", "cacheMinutes", "preview",
    ];

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, CancellationToken cancellationToken)
    {
        var preview = ReadText(arguments, "preview");

        if (preview is not null and not ("llms.txt" or "llms-full.txt"))
        {
            return "Nothing was changed: preview must be llms.txt or llms-full.txt.";
        }

        var changes = arguments.Keys.Where(name => name != "preview").ToList();
        LlmsTxtSettings settings;

        if (changes.Count == 0)
        {
            settings = await services.GetRequiredService<ISiteService>().GetSettingsAsync<LlmsTxtSettings>();
        }
        else
        {
            if (!TryReadInteger(arguments, "itemsPerType", 1, LlmsTxtSettings.MaxItemsPerType, out var itemsPerType, out var error) ||
                !TryReadInteger(arguments, "fullMaxItems", 1, 5000, out var fullMaxItems, out error) ||
                !TryReadInteger(arguments, "fullMaxKilobytes", 16, 20 * 1024, out var fullMaxKilobytes, out error) ||
                !TryReadInteger(arguments, "cacheMinutes", 1, 24 * 60, out var cacheMinutes, out error))
            {
                return error;
            }

            var pageTypes = (await services.GetRequiredService<IContentDefinitionManager>().ListPageTypesAsync())
                .Select(type => type.Name)
                .ToHashSet(StringComparer.Ordinal);
            var contentTypes = ReadTexts(arguments, "contentTypes");
            var optionalContentTypes = ReadTexts(arguments, "optionalContentTypes");

            if ((contentTypes ?? []).Concat(optionalContentTypes ?? []).FirstOrDefault(type => !pageTypes.Contains(type)) is { } unknownType)
            {
                return $"Nothing was changed: '{unknownType}' is not a content type with pages. The types that can be listed are: {string.Join(", ", pageTypes.Order(StringComparer.Ordinal))}.";
            }

            var keyLinks = arguments.ContainsKey("keyLinks") ? ReadRawText(arguments, "keyLinks")?.Trim() : null;

            if (!string.IsNullOrEmpty(keyLinks) && !LlmsTxtWriter.ParseLinks(keyLinks).Any())
            {
                return "Nothing was changed: write each key link as [Title](/path) or [Title](/path): notes, one per line.";
            }

            settings = await UpdateSiteSettingsAsync<LlmsTxtSettings>(services, settings =>
            {
                settings.Enabled = ReadBoolean(arguments, "enabled") ?? settings.Enabled;
                settings.FullEnabled = ReadBoolean(arguments, "fullEnabled") ?? settings.FullEnabled;
                settings.MarkdownPagesEnabled = ReadBoolean(arguments, "markdownPagesEnabled") ?? settings.MarkdownPagesEnabled;
                settings.AdvertiseMarkdown = ReadBoolean(arguments, "advertiseMarkdown") ?? settings.AdvertiseMarkdown;
                SetText(arguments, "title", value => settings.Title = value);
                SetText(arguments, "summary", value => settings.Summary = value);
                SetText(arguments, "details", value => settings.Details = value);
                SetText(arguments, "keyLinksTitle", value => settings.KeyLinksTitle = value);
                SetText(arguments, "keyLinks", value => settings.KeyLinks = value);

                if (contentTypes is not null)
                {
                    settings.ContentTypes = contentTypes.ToArray();
                }

                if (optionalContentTypes is not null)
                {
                    settings.OptionalContentTypes = optionalContentTypes.ToArray();
                }

                // A type is listed once: the main list wins over the optional one, as in the settings editor.
                settings.OptionalContentTypes = (settings.OptionalContentTypes ?? [])
                    .Where(type => !(settings.ContentTypes ?? []).Contains(type))
                    .ToArray();
                settings.ItemsPerType = itemsPerType ?? settings.ItemsPerType;
                settings.FullMaxItems = fullMaxItems ?? settings.FullMaxItems;
                settings.FullMaxKilobytes = fullMaxKilobytes ?? settings.FullMaxKilobytes;
                settings.CacheMinutes = cacheMinutes ?? settings.CacheMinutes;
            });

            services.GetRequiredService<ISignal>().DeferredSignalToken(LlmsTxtService.CacheSignal);
        }

        string content = null;
        var truncated = false;

        if (preview is not null)
        {
            var variant = preview == "llms.txt" ? LlmsTxtVariant.Index : LlmsTxtVariant.Full;

            content = LlmsTxtService.IsServed(settings, variant)
                ? await services.GetRequiredService<LlmsTxtService>().BuildAsync(variant, settings, cancellationToken)
                : null;
            truncated = content?.Length > MaximumPreviewLength;
            content = truncated ? content[..MaximumPreviewLength] : content;
        }

        var staticFiles = services.GetService<IStaticFileProvider>();

        return ToJson(new
        {
            saved = changes.Count > 0,
            settings,
            staticFileOverrides = staticFiles?.GetFileInfo(LlmsTxtEndpoints.IndexFileName).Exists == true,
            preview = preview is null
                ? null
                : new
                {
                    file = preview,
                    served = content is not null,
                    content,
                    truncated,
                },
            message = changes.Count > 0 ? "Saved. The files are built again on their next request." : null,
        });
    }

    private static void SetText(AIFunctionArguments arguments, string name, Action<string> set)
    {
        if (arguments.ContainsKey(name))
        {
            var value = ReadRawText(arguments, name)?.Trim();

            set(string.IsNullOrEmpty(value) ? null : value);
        }
    }
}
