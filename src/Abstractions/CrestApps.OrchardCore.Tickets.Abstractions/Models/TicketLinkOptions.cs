using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Tickets.Models;

/// <summary>
/// Names the kinds of record tickets link to for which no module registers an
/// <see cref="Records.IRecordSource"/>, such as a conversation. A ticket shows the name of the kind instead of the record.
/// </summary>
public sealed class TicketLinkOptions
{
    /// <summary>
    /// Gets the names by the kind of the record.
    /// </summary>
    public IDictionary<string, LocalizationSource> RecordKindNames { get; } = new Dictionary<string, LocalizationSource>(StringComparer.OrdinalIgnoreCase);
}
