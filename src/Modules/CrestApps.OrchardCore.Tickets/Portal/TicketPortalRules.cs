using CrestApps.OrchardCore.Tickets.Models;

namespace CrestApps.OrchardCore.Tickets.Portal;

internal static class TicketPortalRules
{
    // Whether a desk takes tickets of a type: a desk that names no types takes them all.
    internal static bool Takes(TicketDesk desk, string contentType)
        => desk.TicketTypes.Count == 0 || desk.TicketTypes.Contains(contentType, StringComparer.OrdinalIgnoreCase);

    internal static string StatusLabel(Dictionary<string, TicketStatus> statuses, TicketPart part)
        => part.StatusId is not null && statuses.TryGetValue(part.StatusId, out var status)
            ? string.IsNullOrWhiteSpace(status.CustomerLabel) ? status.Name : status.CustomerLabel
            : null;
}
