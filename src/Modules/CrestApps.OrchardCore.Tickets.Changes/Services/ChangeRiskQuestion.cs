namespace CrestApps.OrchardCore.Tickets.Changes.Services;

/// <summary>
/// A question of the risk questionnaire.
/// </summary>
public sealed class ChangeRiskQuestion
{
    /// <summary>
    /// Gets or sets the question's key, which the rules and the answers name.
    /// </summary>
    public string Key { get; set; }

    /// <summary>
    /// Gets or sets the question.
    /// </summary>
    public string Text { get; set; }

    /// <summary>
    /// Gets or sets the answers a person picks from.
    /// </summary>
    public List<string> Choices { get; set; } = [];
}
