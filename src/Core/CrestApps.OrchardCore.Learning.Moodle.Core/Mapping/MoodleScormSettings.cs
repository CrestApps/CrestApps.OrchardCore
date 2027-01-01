using System.Globalization;
using CrestApps.OrchardCore.Learning.Models;

namespace CrestApps.OrchardCore.Learning.Moodle.Core;

/// <summary>
/// Maps the settings of a Moodle SCORM activity the site keeps: a window of its own, the attempts and which attempt
/// grades.
/// </summary>
public static class MoodleScormSettings
{
    /// <summary>
    /// Gets whether the package opens in a new window.
    /// </summary>
    /// <param name="scorm">The activity.</param>
    /// <returns><see langword="true"/> for a new window.</returns>
    public static bool OpensInNewWindow(MoodleActivity scorm)
    {
        ArgumentNullException.ThrowIfNull(scorm);

        return scorm.Get("popup") == "1";
    }

    /// <summary>
    /// Gets the number of attempts, or <see langword="null"/> for no limit.
    /// </summary>
    /// <param name="scorm">The activity.</param>
    /// <returns>The limit.</returns>
    public static int? MaxAttempts(MoodleActivity scorm)
    {
        ArgumentNullException.ThrowIfNull(scorm);

        return int.TryParse(scorm.Get("maxattempt"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var attempts) && attempts > 0 ? attempts : null;
    }

    /// <summary>
    /// Gets which attempts set the score (Moodle's <c>whatgrade</c>: highest, average, first, last).
    /// </summary>
    /// <param name="scorm">The activity.</param>
    /// <returns>The grading method.</returns>
    public static GradingMethod Grading(MoodleActivity scorm)
    {
        ArgumentNullException.ThrowIfNull(scorm);

        return scorm.Get("whatgrade") switch
        {
            "1" => GradingMethod.Average,
            "2" => GradingMethod.First,
            "3" => GradingMethod.Latest,
            _ => GradingMethod.Highest,
        };
    }
}
