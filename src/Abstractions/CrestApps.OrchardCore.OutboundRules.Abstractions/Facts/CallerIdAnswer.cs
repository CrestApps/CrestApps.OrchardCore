namespace CrestApps.OrchardCore.OutboundRules.Facts;

/// <summary>
/// What one list of numbers says about a number.
/// </summary>
/// <param name="Ownership">Whose it is.</param>
/// <param name="CanBeCalledBack">Whether calling it reaches the site.</param>
public sealed record CallerIdAnswer(
    CallerIdOwnership Ownership,
    bool CanBeCalledBack);
