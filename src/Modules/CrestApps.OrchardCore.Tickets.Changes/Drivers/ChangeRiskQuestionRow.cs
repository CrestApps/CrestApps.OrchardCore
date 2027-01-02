namespace CrestApps.OrchardCore.Tickets.Changes.Drivers;

/// <summary>
/// A question row of the Change Risk card.
/// </summary>
public class ChangeRiskQuestionRow
{
    /// <summary>
    /// Gets or sets the key.
    /// </summary>
    public string Key { get; set; }

    /// <summary>
    /// Gets or sets the question.
    /// </summary>
    public string Text { get; set; }

    /// <summary>
    /// Gets or sets the answers, separated by commas.
    /// </summary>
    public string Choices { get; set; }
}
