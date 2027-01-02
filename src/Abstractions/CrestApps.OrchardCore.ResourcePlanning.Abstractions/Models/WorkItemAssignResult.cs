namespace CrestApps.OrchardCore.ResourcePlanning.Models;

/// <summary>
/// What became of giving a work item to a person.
/// </summary>
public sealed class WorkItemAssignResult
{
    /// <summary>
    /// Gets a result for a source that can't assign its work.
    /// </summary>
    public static WorkItemAssignResult NotSupported { get; } = new() { Errors = ["not-supported"] };

    /// <summary>
    /// Gets or sets why it was refused; empty when the work was assigned.
    /// </summary>
    public IReadOnlyList<string> Errors { get; set; } = [];

    /// <summary>
    /// Gets whether the work was assigned.
    /// </summary>
    public bool Succeeded => Errors.Count == 0;
}
