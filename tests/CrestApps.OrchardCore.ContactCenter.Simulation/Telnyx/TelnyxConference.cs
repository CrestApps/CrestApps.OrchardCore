namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// A conference at the simulated Telnyx.
/// </summary>
/// <param name="id">Its id.</param>
/// <param name="name">Its name.</param>
internal sealed class TelnyxConference(string id, string name)
{
    /// <summary>
    /// Gets its id.
    /// </summary>
    public string Id { get; } = id;

    /// <summary>
    /// Gets its name.
    /// </summary>
    public string Name { get; } = name;

    /// <summary>
    /// Gets the legs in it, in the order they came.
    /// </summary>
    public List<string> Participants { get; } = [];

    /// <summary>
    /// Gets the legs in it that are on hold.
    /// </summary>
    public HashSet<string> Held { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets the legs that end the conference when they leave.
    /// </summary>
    public HashSet<string> EndsWith { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets or sets whether it is over.
    /// </summary>
    public bool HasEnded { get; set; }
}
