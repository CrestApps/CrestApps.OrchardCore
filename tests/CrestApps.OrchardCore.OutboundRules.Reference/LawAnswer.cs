namespace CrestApps.OrchardCore.OutboundRules.Reference;

/// <summary>
/// Whether a contact is lawful.
/// </summary>
/// <param name="Problems">What is against it. Nothing when it is lawful.</param>
public sealed record LawAnswer(IReadOnlyList<string> Problems)
{
    /// <summary>
    /// Gets a value indicating whether it is lawful.
    /// </summary>
    public bool IsLawful => Problems.Count == 0;
}
