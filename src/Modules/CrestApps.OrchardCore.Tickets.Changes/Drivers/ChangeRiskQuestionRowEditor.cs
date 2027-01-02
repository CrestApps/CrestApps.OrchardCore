namespace CrestApps.OrchardCore.Tickets.Changes.Drivers;

/// <summary>
/// A question row of the Change Risk card, as one row of its repeater.
/// </summary>
/// <param name="Prefix">The list's field name.</param>
/// <param name="Key">The row's key, or <c>__KEY__</c> in the repeater's template.</param>
/// <param name="Row">The row.</param>
public sealed record ChangeRiskQuestionRowEditor(string Prefix, string Key, ChangeRiskQuestionRow Row);
