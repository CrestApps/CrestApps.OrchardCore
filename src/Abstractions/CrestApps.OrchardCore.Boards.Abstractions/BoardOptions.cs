namespace CrestApps.OrchardCore.Boards;

/// <summary>
/// The registered board sources.
/// </summary>
public sealed class BoardOptions
{
    /// <summary>
    /// Gets the source of each kind, by kind.
    /// </summary>
    public Dictionary<string, Type> Sources { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets the names of user properties an earlier version kept pinned boards under, read while a user has no pins of
    /// their own yet (the Tickets module kept them as <c>TicketBoardPinsPart</c>).
    /// </summary>
    public List<string> EarlierPinProperties { get; } = [];
}
