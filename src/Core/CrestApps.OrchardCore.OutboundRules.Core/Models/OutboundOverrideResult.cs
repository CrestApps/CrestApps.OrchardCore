namespace CrestApps.OrchardCore.OutboundRules.Core.Models;

/// <summary>
/// Says whether a person could set a refusal aside.
/// </summary>
public sealed class OutboundOverrideResult
{
    /// <summary>
    /// Gets whether the refusal is set aside, so the same attempt can be made now.
    /// </summary>
    public bool Succeeded => Error is null;

    /// <summary>
    /// Gets why not, in words for the person.
    /// </summary>
    public string Error { get; init; }

    /// <summary>
    /// Gets whether the person isn't allowed to, rather than having asked for something that can't be done.
    /// </summary>
    public bool IsForbidden { get; init; }
}
