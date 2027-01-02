using System.Text.Json;
using CrestApps.Core.AI.Extensions;
using Microsoft.Extensions.AI;

namespace CrestApps.OrchardCore.Tickets.AI.Batches;

/// <summary>
/// A reply the model asks to prepare.
/// </summary>
/// <param name="Ticket">The id or number of the ticket.</param>
/// <param name="Body">The text.</param>
/// <param name="StatusId">The status to move the ticket to, or <see langword="null"/>.</param>
internal sealed record TicketReplyRequest(string Ticket, string Body, string StatusId)
{
    /// <summary>
    /// Reads the replies of a call.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <returns>The replies, or <see langword="null"/> when they can't be read.</returns>
    public static IReadOnlyList<TicketReplyRequest> Read(AIFunctionArguments arguments)
    {
        if (!arguments.TryGetFirst("replies", out var value) || value is null)
        {
            return null;
        }

        var element = value is JsonElement given
            ? given
            : JsonSerializer.SerializeToElement(value, JsonSerializerOptions.Web);

        if (element.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var replies = new List<TicketReplyRequest>();

        foreach (var item in element.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object ||
                item.EnumerateObject().Any(property => property.Name is not ("ticket" or "body" or "setStatusId")) ||
                Text(item, "ticket") is not { } ticket ||
                Text(item, "body") is not { } body)
            {
                return null;
            }

            replies.Add(new TicketReplyRequest(ticket, body, Text(item, "setStatusId")));
        }

        return replies;
    }

    private static string Text(JsonElement item, string name)
        => item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value.GetString())
            ? value.GetString().Trim()
            : null;
}
