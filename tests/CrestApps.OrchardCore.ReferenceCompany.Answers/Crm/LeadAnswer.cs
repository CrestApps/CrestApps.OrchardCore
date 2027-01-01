namespace CrestApps.OrchardCore.ReferenceCompany;

/// <summary>
/// How a lead stands, and how the company may reach the person.
/// </summary>
/// <param name="Key">The key of the lead.</param>
/// <param name="Status">The name of its status.</param>
/// <param name="IsOpen">Whether somebody still works on it. One that was closed or became a customer's contact is not open.</param>
/// <param name="Channels">The ways the person may be reached: Phone, SMS and Email.</param>
/// <param name="Blocks">Why each of the other ways may not be used, by way.</param>
public sealed record LeadAnswer(
    string Key,
    string Status,
    bool IsOpen,
    IReadOnlyList<string> Channels,
    IReadOnlyDictionary<string, string> Blocks)
{
    /// <summary>
    /// Gets whether the lead may be contacted in any way.
    /// </summary>
    public bool MayBeContacted => IsOpen && Channels.Count > 0;
}
