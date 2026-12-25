using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AI.Suggestions.Models;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.AI.Suggestions.Drivers;

/// <summary>
/// Shows a suggestion in its list (List and Grid layouts).
/// </summary>
public sealed class AISuggestionDisplayDriver : DisplayDriver<AISuggestion>
{
    /// <inheritdoc/>
    public override Task<IDisplayResult> DisplayAsync(AISuggestion suggestion, BuildDisplayContext context)
    {
        if (context.DisplayType is not (OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid))
        {
            return Task.FromResult<IDisplayResult>(null);
        }

        if (context.Shape is Shape row)
        {
            row.Classes.Add("item");
            row.Attributes["data-filter-value"] = $"{suggestion.Kind} {suggestion.Subject}".ToLowerInvariant();
        }

        return CombineAsync(
            View("AISuggestion_Fields_SummaryAdmin", suggestion)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("AISuggestion_Tags_SummaryAdmin", suggestion)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Details:5"),
            View("AISuggestion_Buttons_SummaryAdmin", suggestion).Location("Actions:5"));
    }
}

/// <summary>
/// The names of the suggestion states, and the fields of a suggestion's result as people read them.
/// </summary>
internal static class AISuggestionNames
{
    public static string Status(IStringLocalizer S, AISuggestionStatus status)
        => status switch
        {
            AISuggestionStatus.Pending => S["Waiting for a decision"],
            AISuggestionStatus.Accepted => S["Accepted"],
            AISuggestionStatus.Rejected => S["Rejected"],
            AISuggestionStatus.AutoApplied => S["Applied by a rule"],
            _ => S["Undone"],
        };

    // A result's top-level values, flattened for the page; nested lists show as their items' text.
    public static IReadOnlyList<KeyValuePair<string, string>> Fields(JsonObject result)
    {
        if (result is null)
        {
            return [];
        }

        var fields = new List<KeyValuePair<string, string>>();

        foreach (var property in result)
        {
            if (property.Key == "applied" || property.Value is null)
            {
                continue;
            }

            fields.Add(new(property.Key, Text(property.Value)));
        }

        return fields;
    }

    private static string Text(JsonNode node)
        => node switch
        {
            JsonValue value => value.ToString(),
            JsonArray array => string.Join("; ", array.Where(item => item is not null).Select(Text)),
            JsonObject value => string.Join(", ", value.Where(item => item.Value is not null).Select(item => $"{item.Key}: {Text(item.Value)}")),
            _ => null,
        };
}
