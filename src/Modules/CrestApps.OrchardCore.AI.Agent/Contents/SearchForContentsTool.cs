using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.AI.Extensions;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;
using OrchardCore.Contents.Services;
using OrchardCore.Contents.ViewModels;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.Json;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.AI.Agent.Contents;

/// <summary>
/// Searches content items by title, with the parser and the query service of the admin Content Items page.
/// </summary>
public sealed class SearchForContentsTool : AIFunction
{
    public const string TheName = "searchForContentItems";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "term": {
          "type": "string",
          "description": "The text to find in the title of the items: words, AND, OR and NOT, and a phrase in double quotes that is matched whole."
        },
        "pageNumber": {
          "type": "integer",
          "description": "The page number of results to return.",
          "default": 1
        }
      },
      "required": [
        "term"
      ],
      "additionalProperties": false
    }
    """);

    public override string Name => TheName;

    public override string Description => "Search for content items whose title matches the given text, along with a way to paginate the results. It returns the latest version of each item, which can be a draft: Published says whether that version is the published one.";

    public override JsonElement JsonSchema => _jsonSchema;

    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object>()
    {
        ["Strict"] = false,
    };

    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        ArgumentNullException.ThrowIfNull(arguments.Services);

        var logger = arguments.Services.GetRequiredService<ILogger<SearchForContentsTool>>();

        if (logger.IsEnabled(LogLevel.Debug))
        {
            logger.LogDebug("AI tool '{ToolName}' invoked.", TheName);
        }

        var contentManager = arguments.Services.GetRequiredService<IContentManager>();

        var options = arguments.Services.GetRequiredService<IOptions<DocumentJsonSerializerOptions>>().Value;
        var pagerOptions = arguments.Services.GetRequiredService<IOptions<PagerOptions>>().Value;

        if (!arguments.TryGetFirstString("term", out var term) || AdminListSearchText.AsTyped(term) is not { } searchText)
        {
            logger.LogWarning("AI tool '{ToolName}': Unable to find a term argument in the function arguments.", TheName);

            return "Unable to find a term argument in the function arguments.";
        }

        var page = arguments.GetFirstValueOrDefault("pageNumber", 1);

        var startingIndex = (Math.Max(1, page) - 1) * pagerOptions.PageSize;

        // The query service runs the parsed filter only, so the text has to be in it to filter anything.
        var listOptions = new ContentOptionsViewModel
        {
            FilterResult = arguments.Services.GetRequiredService<IContentsAdminListFilterParser>().Parse(searchText),
        };

        if (!listOptions.FilterResult.Any(node => string.Equals(node.TermName, ContentsAdminListFilterOptions.DefaultTermName, StringComparison.OrdinalIgnoreCase)))
        {
            return "Nothing was searched: the term could not be read. Use plain words, or put a phrase in double quotes.";
        }

        listOptions.FilterResult.MapTo(listOptions);

        var query = await CallerContentsListQuery.QueryAsync(arguments.Services, listOptions, cancellationToken);

        var contentItemsCount = await query.CountAsync(cancellationToken);

        var listed = await query.Skip(startingIndex)
            .Take(pagerOptions.PageSize)
            .ListAsync(contentManager);
        var contentItems = await CallerContentsListQuery.WithoutHiddenDraftsAsync(arguments.Services, listed, cancellationToken);
        var note = await CallerContentsListQuery.GetNoteAsync(arguments.Services, cancellationToken);
        var noteProperty = note is null ? string.Empty : $",\n\"note\": {JsonSerializer.Serialize(note)}";

        var found = new JsonArray();

        foreach (var contentItem in contentItems)
        {
            var json = JsonSerializer.SerializeToNode(contentItem, options.SerializerOptions).AsObject();

            await ContentItemDates.ToLocalAsync(arguments.Services, json, contentItem.ContentType);
            found.Add((JsonNode)json);
        }

        if (logger.IsEnabled(LogLevel.Debug))
        {
            logger.LogDebug("AI tool '{ToolName}' completed.", TheName);
        }

        return
        $$"""
{
"contentItems": {{found.ToJsonString(options.SerializerOptions)}},
"contentItemsCount": {{contentItemsCount}},
"totalPages": {{Math.Ceiling((double)contentItemsCount / pagerOptions.PageSize)}},
"pageSize": {{pagerOptions.PageSize}}{{noteProperty}}
}
""";
    }
}
