namespace CrestApps.OrchardCore.OutboundRules.Reference;

/// <summary>
/// A call or a text somebody wants to make, with what is known of the person.
/// </summary>
public sealed record PlannedContact
{
    /// <summary>
    /// Gets the moment.
    /// </summary>
    public required DateTime AtUtc { get; init; }

    /// <summary>
    /// Gets a value indicating whether it is a text. A call otherwise.
    /// </summary>
    public bool IsText { get; init; }

    /// <summary>
    /// Gets what it is for.
    /// </summary>
    public ContactReason Reason { get; init; }

    /// <summary>
    /// Gets how it is made.
    /// </summary>
    public ContactWay Way { get; init; }

    /// <summary>
    /// Gets what it is about.
    /// </summary>
    public string Subject { get; init; }

    /// <summary>
    /// Gets where the person may be. It has to be lawful in every one of them.
    /// </summary>
    public required IReadOnlyList<PossiblePlace> Places { get; init; }

    /// <summary>
    /// Gets what the person agreed to.
    /// </summary>
    public IReadOnlyList<Agreement> Agreements { get; init; } = [];

    /// <summary>
    /// Gets what was tried before.
    /// </summary>
    public IReadOnlyList<EarlierContact> Earlier { get; init; } = [];

    /// <summary>
    /// Gets a value indicating whether the person said stop in a call.
    /// </summary>
    public bool SaidStopToCalls { get; init; }

    /// <summary>
    /// Gets a value indicating whether the person said stop to a text.
    /// </summary>
    public bool SaidStopToTexts { get; init; }

    /// <summary>
    /// Gets what is known of the number in the registry of its country.
    /// </summary>
    public RegistryKnowledge Registry { get; init; }

    /// <summary>
    /// Gets how many days old that knowledge is.
    /// </summary>
    public int RegistryAgeDays { get; init; }

    /// <summary>
    /// Gets a value indicating whether the number is known to have gone to somebody else since.
    /// </summary>
    public bool HasNewOwner { get; init; }

    /// <summary>
    /// Gets when the person asked to be called back.
    /// </summary>
    public DateTime? AskedToCallBackUtc { get; init; }
}
