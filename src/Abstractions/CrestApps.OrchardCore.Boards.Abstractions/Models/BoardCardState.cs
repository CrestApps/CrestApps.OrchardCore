namespace CrestApps.OrchardCore.Boards.Models;

/// <summary>
/// Where a card stands for a viewer, before it is moved.
/// </summary>
public sealed class BoardCardState
{
    /// <summary>
    /// Gets the record's id.
    /// </summary>
    public string Id { get; init; }

    /// <summary>
    /// Gets how messages name the record, such as <em>ticket T-00042</em>.
    /// </summary>
    public string Name { get; init; }

    /// <summary>
    /// Gets the record's status now.
    /// </summary>
    public string StatusId { get; init; }

    /// <summary>
    /// Gets whether the viewer may change the record.
    /// </summary>
    public bool CanEdit { get; init; }
}
