using System.Globalization;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Learners;

/// <summary>
/// Tells whether an enrollment is as a move left it. The mark is on the enrollment itself, as several kinds of records of
/// Moodle make one.
/// </summary>
internal static class MoodleLearnerVersion
{
    private const string Property = "MoodleVersion";

    /// <summary>
    /// Gets whether somebody, or the learner, changed the enrollment since.
    /// </summary>
    /// <param name="enrollment">The enrollment.</param>
    /// <param name="progress">Its progress.</param>
    /// <returns><see langword="true"/> if it changed.</returns>
    public static bool IsChanged(Enrollment enrollment, EnrollmentProgress progress)
        => !enrollment.Properties.TryGetValue(Property, out var version) || version?.ToString() != Compute(enrollment, progress);

    /// <summary>
    /// Marks the enrollment as the move leaves it.
    /// </summary>
    /// <param name="enrollment">The enrollment.</param>
    /// <param name="progress">Its progress.</param>
    public static void Mark(Enrollment enrollment, EnrollmentProgress progress)
        => enrollment.Properties[Property] = Compute(enrollment, progress);

    // A period that ends by itself is no change of anybody.
    private static string Compute(Enrollment enrollment, EnrollmentProgress progress)
        => MoodleHash.Of(
        [
            (enrollment.Status == EnrollmentStatus.Expired ? EnrollmentStatus.Active : enrollment.Status).ToString(),
            Format(enrollment.CompletedUtc),
            Format(enrollment.Grade),
            enrollment.Passed?.ToString(),
            .. enrollment.Grants
                .OrderBy(grant => grant.Source, StringComparer.Ordinal)
                .ThenBy(grant => grant.SourceId, StringComparer.Ordinal)
                .Select(grant => $"{grant.Source}|{grant.SourceId}|{Format(grant.AccessEndsUtc)}"),
            .. (progress?.Items ?? [])
                .OrderBy(item => item.ContentItemId, StringComparer.Ordinal)
                .Select(item => $"{item.ContentItemId}|{item.State}|{Format(item.Score)}|{item.Passed}|{Format(item.CompletedUtc)}"),
        ]);

    private static string Format(DateTime? value)
        => value?.Ticks.ToString(CultureInfo.InvariantCulture);

    private static string Format(decimal? value)
        => value?.ToString("0.#####", CultureInfo.InvariantCulture);
}
