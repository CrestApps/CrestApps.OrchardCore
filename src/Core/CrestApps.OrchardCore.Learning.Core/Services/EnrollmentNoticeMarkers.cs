using System.Globalization;
using CrestApps.OrchardCore.Learning.Models;

namespace CrestApps.OrchardCore.Learning.Core.Services;

/// <summary>
/// The marks on an enrollment that say which notices of <see cref="LearningUpkeep"/> were raised, each with the date it
/// was raised for, so a new date raises a new notice.
/// </summary>
public static class EnrollmentNoticeMarkers
{
    /// <summary>
    /// Writes a date as a mark keeps it.
    /// </summary>
    /// <param name="value">The date, in UTC.</param>
    /// <returns>The text.</returns>
    public static string Format(DateTime? value)
        => value?.ToString("O", CultureInfo.InvariantCulture);

    /// <summary>
    /// Marks the notices whose day has come as raised, without raising them, for an enrollment written as it was in
    /// another system. A notice whose day is still to come is raised on its day.
    /// </summary>
    /// <param name="enrollment">The enrollment.</param>
    /// <param name="options">The options that say when a notice is due.</param>
    /// <param name="now">The current time, in UTC.</param>
    public static void SpendPassed(Enrollment enrollment, LearningUpkeepOptions options, DateTime now)
    {
        ArgumentNullException.ThrowIfNull(enrollment);
        ArgumentNullException.ThrowIfNull(options);

        var lastActivity = enrollment.LastActivityUtc ?? enrollment.CreatedUtc;

        SpendWhen(enrollment.AccessEndsUtc <= now.AddDays(options.AccessEndingNoticeDays), LearningUpkeep.AccessEndingMarker, enrollment.AccessEndsUtc);
        SpendWhen(enrollment.DueUtc <= now.AddDays(options.DueSoonDays), LearningUpkeep.DueSoonMarker, enrollment.DueUtc);
        SpendWhen(enrollment.DueUtc <= now, LearningUpkeep.OverdueMarker, enrollment.DueUtc);
        SpendWhen(lastActivity <= now.AddDays(-options.InactiveDays), LearningUpkeep.InactiveMarker, lastActivity);

        void SpendWhen(bool passed, string marker, DateTime? date)
        {
            if (passed)
            {
                enrollment.Properties[marker] = Format(date);
            }
        }
    }
}
