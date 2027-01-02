namespace CrestApps.OrchardCore.Tickets.Changes.Services;

/// <summary>
/// A change's planned window and the configuration items it affects, as the overlap check reads it.
/// </summary>
/// <param name="TicketId">The change's ticket.</param>
/// <param name="Number">The ticket number.</param>
/// <param name="StartUtc">When it is planned to start.</param>
/// <param name="EndUtc">When it is planned to end.</param>
/// <param name="AssetIds">The assets it affects.</param>
public sealed record ChangeWindow(string TicketId, string Number, DateTime StartUtc, DateTime EndUtc, IReadOnlyCollection<string> AssetIds);
