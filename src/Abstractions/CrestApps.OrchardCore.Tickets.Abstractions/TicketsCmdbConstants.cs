namespace CrestApps.OrchardCore.Tickets;

/// <summary>
/// The names of the configuration management features of tickets: tickets linked to the assets they affect, and
/// changes. They are stored on records and links, so they never change.
/// </summary>
public static partial class TicketsCmdbConstants
{
    /// <summary>
    /// The record kind of an asset, as the Assets module names it.
    /// </summary>
    public const string AssetRecordKind = "Asset";
}
