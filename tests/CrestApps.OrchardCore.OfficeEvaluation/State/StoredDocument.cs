using System.Text.Json.Nodes;

namespace CrestApps.OrchardCore.OfficeEvaluation.State;

/// <summary>
/// A document as the site stored it at some moment.
/// </summary>
/// <param name="Area">The area of documents it belongs to.</param>
/// <param name="Id">Its id in the area.</param>
/// <param name="Facts">What it says, or <see langword="null"/> when it was deleted.</param>
public sealed record StoredDocument(string Area, string Id, JsonObject Facts)
{
    /// <summary>
    /// Reads a row of a table with documents.
    /// </summary>
    /// <param name="table">The table.</param>
    /// <param name="number">The row's id.</param>
    /// <param name="type">The type of the document.</param>
    /// <param name="content">The document as JSON.</param>
    /// <param name="isDeleted">Whether the row was deleted.</param>
    /// <returns>The document, or <see langword="null"/> for one that says nothing about the company.</returns>
    internal static StoredDocument Read(string table, long number, string type, string content, bool isDeleted = false)
    {
        // "CrestApps.OrchardCore.Orders.Core.Models.Order, CrestApps.OrchardCore.Orders.Core" is an Order.
        var name = type.Split(',')[0];
        name = name.Substring(name.LastIndexOfAny(['.', '+']) + 1);

        // A key that the site makes for itself when something first needs it, which can be at any time.
        if (name == "KeyedHashKeyDocument")
        {
            return null;
        }

        var facts = JsonNode.Parse(content) as JsonObject ?? new JsonObject { ["Value"] = content };

        if (name == "ContentItem")
        {
            // Every change of a content item is a new document, so the item is read as its latest version is.
            return facts["Latest"]?.GetValue<bool>() == true
                ? new StoredDocument($"{StateCoverage.DocumentsPrefix}ContentItem/{facts["ContentType"]?.GetValue<string>()}", facts["ContentItemId"].GetValue<string>(), isDeleted ? null : Flatten(facts))
                : null;
        }

        // The templates that come with a module get new ids whenever the site starts.
        if (name == "AIProfileTemplate")
        {
            facts.Remove("ItemId");
        }

        return new StoredDocument($"{StateCoverage.DocumentsPrefix}{name}", $"{table}:{number}", isDeleted ? null : facts);
    }

    // The fields of a part are facts of their own, such as TicketPart.StatusId.
    private static JsonObject Flatten(JsonObject contentItem)
        => new(contentItem.SelectMany(property => property.Value is JsonObject part
            ? part.Select(field => KeyValuePair.Create($"{property.Key}.{field.Key}", field.Value?.DeepClone()))
            : [KeyValuePair.Create(property.Key, property.Value?.DeepClone())]));
}
