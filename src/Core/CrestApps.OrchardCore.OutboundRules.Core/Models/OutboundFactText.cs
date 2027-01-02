namespace CrestApps.OrchardCore.OutboundRules.Core.Models;

/// <summary>
/// A fact in words.
/// </summary>
/// <param name="Key">The fact's key.</param>
/// <param name="Label">What the fact is about.</param>
/// <param name="Lines">What was known.</param>
/// <param name="IsMissing">Whether the fact couldn't be read.</param>
public sealed record OutboundFactText(
    string Key,
    string Label,
    IReadOnlyList<string> Lines,
    bool IsMissing);
