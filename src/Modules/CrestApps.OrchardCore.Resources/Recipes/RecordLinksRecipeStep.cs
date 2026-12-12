using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Records;
using Microsoft.Extensions.Options;
using OrchardCore.Recipes.Models;
using OrchardCore.Recipes.Services;

namespace CrestApps.OrchardCore.Resources.Recipes;

/// <summary>
/// Imports record links. A link that already exists, in either direction, is kept once; a link of a kind no enabled
/// feature registers is refused, so the importing site enables the features that make the links first.
/// </summary>
internal sealed class RecordLinksRecipeStep : NamedRecipeStepHandler
{
    /// <summary>
    /// The property that holds the links.
    /// </summary>
    public const string LinksProperty = "Links";

    internal static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly IRecordLinkStore _store;
    private readonly RecordLinkOptions _options;

    public RecordLinksRecipeStep(IRecordLinkStore store, IOptions<RecordLinkOptions> options)
        : base(RecordLinkConstants.RecipeStepName)
    {
        _store = store;
        _options = options.Value;
    }

    protected override async Task HandleAsync(RecipeExecutionContext context)
    {
        foreach (var node in (context.Step[LinksProperty] as JsonArray ?? []).OfType<JsonObject>())
        {
            var values = node.Deserialize<RecordLink>(JsonOptions);

            if (values is null || values.From.IsEmpty || values.To.IsEmpty || string.IsNullOrWhiteSpace(values.Kind))
            {
                context.Errors.Add($"{RecordLinkConstants.RecipeStepName}: a link needs From, To (each Kind:Id) and a Kind.");

                continue;
            }

            if (_options.Find(values.Kind) is not { } kind)
            {
                context.Errors.Add($"{RecordLinkConstants.RecipeStepName}: the link kind '{values.Kind}' isn't registered; enable the feature that makes it first.");

                continue;
            }

            await _store.AddAsync(new RecordLink
            {
                ItemId = values.ItemId,
                From = values.From,
                To = values.To,
                Kind = kind.Kind,
                CreatedById = values.CreatedById,
                CreatedUtc = values.CreatedUtc,
            });
        }
    }
}
