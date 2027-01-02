namespace CrestApps.OrchardCore.Tickets.Changes.Drivers;

/// <summary>
/// A weight row of the Change Risk card: an answer to a question and the points it adds.
/// </summary>
public class ChangeRiskWeightRow
{
    /// <summary>
    /// Gets or sets the question's key.
    /// </summary>
    public string Question { get; set; }

    /// <summary>
    /// Gets or sets the answer.
    /// </summary>
    public string Answer { get; set; }

    /// <summary>
    /// Gets or sets the points.
    /// </summary>
    public int Points { get; set; }
}
