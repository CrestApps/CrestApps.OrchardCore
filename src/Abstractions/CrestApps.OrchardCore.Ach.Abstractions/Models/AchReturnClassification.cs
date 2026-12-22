namespace CrestApps.OrchardCore.Ach.Models;

/// <summary>
/// What a return code means for the originator: the action it calls for and the return rates it counts toward.
/// </summary>
public sealed record AchReturnClassification
{
    /// <summary>
    /// Gets the return reason code.
    /// </summary>
    public string ReturnCode { get; init; }

    /// <summary>
    /// Gets a value indicating whether the code is a Nacha return reason code.
    /// </summary>
    public bool IsKnown { get; init; }

    /// <summary>
    /// Gets the action the code calls for.
    /// </summary>
    public AchReturnAction Action { get; init; }

    /// <summary>
    /// Gets a value indicating whether a person must review the return before anything else is sent to the account.
    /// </summary>
    public bool RequiresReview { get; init; }

    /// <summary>
    /// Gets how many times the entry may be presented again after the return; 0 when it may not.
    /// </summary>
    public int MaxRepresentments { get; init; }

    /// <summary>
    /// Gets the kind of return the code is.
    /// </summary>
    public AchReturnKind Kind { get; init; }

    /// <summary>
    /// Gets a value indicating whether the return counts toward the unauthorized return rate.
    /// </summary>
    public bool IsUnauthorized { get; init; }

    /// <summary>
    /// Gets a value indicating whether the return counts toward the administrative return rate.
    /// </summary>
    public bool IsAdministrative { get; init; }
}
