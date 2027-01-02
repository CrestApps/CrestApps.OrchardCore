using System.Globalization;

namespace CrestApps.OrchardCore.Tickets.Changes.Drivers;

/// <summary>
/// The Change Risk card.
/// </summary>
public class ChangeRiskSettingsViewModel
{
    /// <summary>
    /// Gets or sets the questions.
    /// </summary>
    public List<ChangeRiskQuestionRow> Questions { get; set; } = [];

    /// <summary>
    /// Gets or sets the weights of one answer each.
    /// </summary>
    public List<ChangeRiskWeightRow> Weights { get; set; } = [];

    /// <summary>
    /// Gets or sets how many weights of several answers are kept as they are.
    /// </summary>
    public int KeptWeights { get; set; }

    /// <summary>
    /// Gets or sets the least score of a medium risk change.
    /// </summary>
    public int MediumFrom { get; set; }

    /// <summary>
    /// Gets or sets the least score of a high risk change.
    /// </summary>
    public int HighFrom { get; set; }

    /// <summary>
    /// Gets or sets the least score of a critical risk change.
    /// </summary>
    public int CriticalFrom { get; set; }

    /// <summary>
    /// Formats a number for an input.
    /// </summary>
    /// <param name="value">The number.</param>
    /// <returns>The text.</returns>
    public static string Format(int value)
        => value.ToString(CultureInfo.InvariantCulture);
}
