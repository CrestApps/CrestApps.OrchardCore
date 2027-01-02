namespace CrestApps.OrchardCore.DncRegistry.Jobs;

/// <summary>
/// The list a run of <see cref="LocalDncListJob"/> processes.
/// </summary>
internal sealed class LocalDncListJobParameters
{
    /// <summary>
    /// Gets or sets the identifier of the list.
    /// </summary>
    public string ListId { get; set; }
}
