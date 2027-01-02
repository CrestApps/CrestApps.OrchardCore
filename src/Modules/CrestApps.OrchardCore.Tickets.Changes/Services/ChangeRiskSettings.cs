namespace CrestApps.OrchardCore.Tickets.Changes.Services;

/// <summary>
/// The risk questionnaire of changes, under <b>Settings &gt; Service Desk</b>: the questions a change answers, the
/// points each matching rule adds, and the scores from which a change is of medium, high or critical risk.
/// </summary>
public sealed class ChangeRiskSettings
{
    /// <summary>
    /// Gets or sets the questions.
    /// </summary>
    public List<ChangeRiskQuestion> Questions { get; set; } = [];

    /// <summary>
    /// Gets or sets the weights: each rule that the answers meet adds its points.
    /// </summary>
    public List<ChangeRiskWeight> Weights { get; set; } = [];

    /// <summary>
    /// Gets or sets the least score of a medium risk change.
    /// </summary>
    public int MediumFrom { get; set; } = 3;

    /// <summary>
    /// Gets or sets the least score of a high risk change.
    /// </summary>
    public int HighFrom { get; set; } = 6;

    /// <summary>
    /// Gets or sets the least score of a critical risk change.
    /// </summary>
    public int CriticalFrom { get; set; } = 9;

    /// <summary>
    /// Gets the questionnaire a site starts with.
    /// </summary>
    /// <returns>The settings.</returns>
    public static ChangeRiskSettings CreateDefault()
        => new()
        {
            Questions =
            [
                new ChangeRiskQuestion { Key = "outage", Text = "Does the change cause an outage?", Choices = ["No", "Yes"] },
                new ChangeRiskQuestion { Key = "tested", Text = "Was it tested before?", Choices = ["Yes", "No"] },
                new ChangeRiskQuestion { Key = "backout", Text = "Can it be backed out?", Choices = ["Yes", "No"] },
                new ChangeRiskQuestion { Key = "reach", Text = "Who does it affect?", Choices = ["One team", "Several teams", "Everyone"] },
            ],
            Weights =
            [
                ChangeRiskWeight.When("outage", "Yes", 3),
                ChangeRiskWeight.When("tested", "No", 3),
                ChangeRiskWeight.When("backout", "No", 3),
                ChangeRiskWeight.When("reach", "Several teams", 1),
                ChangeRiskWeight.When("reach", "Everyone", 3),
            ],
        };
}
