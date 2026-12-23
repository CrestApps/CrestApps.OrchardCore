namespace CrestApps.OrchardCore.Ach.Models;

/// <summary>
/// The originator a transport moves files for, so one that serves several originators or banks knows which connection
/// to use.
/// </summary>
public sealed class AchTransportOriginator
{
    /// <summary>
    /// Gets or sets the id the caller knows the originator by.
    /// </summary>
    public string Id { get; set; }

    /// <summary>
    /// Gets or sets the originator's name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the routing number of the bank that receives the files.
    /// </summary>
    public string ImmediateDestination { get; set; }

    /// <summary>
    /// Gets or sets who sends the files, as the bank knows it.
    /// </summary>
    public string ImmediateOrigin { get; set; }
}
