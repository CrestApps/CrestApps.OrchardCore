using System.Text.Json;
using CrestApps.Core.AI.Extensions;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Agent.Contents.Access;
using CrestApps.OrchardCore.AI.Agent.Flows;
using Microsoft.Extensions.AI;
using OrchardCore.ContentManagement;
using OrchardCore.Taxonomies.Models;

namespace CrestApps.OrchardCore.AI.Agent.Taxonomies;

/// <summary>
/// Returns the terms of a taxonomy as a flat, ordered tree, or lists the taxonomies of the site.
/// </summary>
public sealed class GetTaxonomyTermsTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "getTaxonomyTerms";

    internal const string TaxonomyContentType = "Taxonomy";

    private const int MaxItems = 500;

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "taxonomy": {
          "type": "string",
          "description": "The taxonomy: its content item ID, its alias (for example categories) or its title. Leave it out to list the taxonomies of the site."
        }
      },
      "required": [],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Returns the terms of a taxonomy as a flat, ordered tree: term ID, title, parent ID, depth and full path. Use it to find term IDs before tagging content or changing the tree; the taxonomy is given by content item ID, alias or title, and without one the taxonomies of the site are listed. For a user who may edit the taxonomy it reads the latest version, which is a draft when the taxonomy has unpublished changes; for anyone else the published one. The version field says which.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object>()
    {
        ["Strict"] = false,
    };

    /// <inheritdoc/>
    protected override ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        return ValueTask.FromResult<object>(Read(arguments));
    }

    private static string Read(AIFunctionArguments arguments)
    {
        // The policy of the tool picked the version of each taxonomy that the caller may see.
        var viewable = arguments.GetAuthorizedRecord<ViewableContentItems>();

        if (viewable is null)
        {
            return "Nothing was read: the user may see no taxonomy.";
        }

        if (!arguments.TryGetFirstString("taxonomy", out _))
        {
            return ListTaxonomies(viewable.Items);
        }

        var taxonomy = viewable.Items[0];

        if (!taxonomy.TryGet<TaxonomyPart>(out var taxonomyPart))
        {
            return $"Content item '{taxonomy.ContentItemId}' is a '{taxonomy.ContentType}', not a taxonomy. Call this tool without a taxonomy to list the taxonomies.";
        }

        var root = NestedContentItemTree.ToJson(arguments.Services, taxonomy);
        var entries = ContentItemListTree.Taxonomy.GetEntries(root);
        var titles = new List<string>();
        var items = new List<object>();

        foreach (var entry in entries.Take(MaxItems))
        {
            var title = NestedContentItemTree.GetString(entry.Item, nameof(ContentItem.DisplayText));

            // The outline lists a term before the terms under it, so the titles down to this term make its path.
            while (titles.Count >= entry.Container.Depth)
            {
                titles.RemoveAt(titles.Count - 1);
            }

            titles.Add(title);

            items.Add(new
            {
                termId = NestedContentItemTree.GetString(entry.Item, nameof(ContentItem.ContentItemId)),
                title,
                parentTermId = entry.Container.OwnerId,
                depth = entry.Container.Depth,
                position = entry.Position,
                path = string.Join(" / ", titles),
            });
        }

        return AgentToolResults.Json(new
        {
            taxonomyContentItemId = taxonomy.ContentItemId,
            displayText = taxonomy.DisplayText,
            termContentType = taxonomyPart.TermContentType,
            version = taxonomy.Published
                ? "published"
                : "draft",
            published = taxonomy.Published,
            note = taxonomy.Published
                ? null
                : "This is a draft of the taxonomy. The site uses the published version until the taxonomy is published.",
            items,
            total = entries.Count,
            truncated = entries.Count > MaxItems
                ? true
                : (bool?)null,
        });
    }

    private static string ListTaxonomies(IReadOnlyList<ContentItem> contentItems)
    {
        var taxonomies = new List<object>();

        foreach (var taxonomy in contentItems)
        {
            taxonomies.Add(new
            {
                taxonomyContentItemId = taxonomy.ContentItemId,
                displayText = taxonomy.DisplayText,
                termContentType = taxonomy.TryGet<TaxonomyPart>(out var taxonomyPart)
                    ? taxonomyPart.TermContentType
                    : null,
                version = taxonomy.Published
                    ? "published"
                    : "draft",
                published = taxonomy.Published,
            });
        }

        return AgentToolResults.Json(new
        {
            taxonomies,
            total = taxonomies.Count,
        });
    }
}
