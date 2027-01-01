using CrestApps.OrchardCore.Learning.Moodle.Core.Records;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Learners;

/// <summary>
/// The enrolments of a source by course and person, as several of them make one enrollment here.
/// </summary>
internal sealed class MoodleEnrolments
{
    private const string CohortMethod = "cohort";

    private readonly Dictionary<string, MoodleRecord> _methods = new(StringComparer.Ordinal);
    private readonly Dictionary<(string CourseId, string PersonId), List<MoodleEnrolmentRow>> _rows = [];

    private MoodleEnrolments()
    {
    }

    /// <summary>
    /// Reads them, once for a source.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <returns>The enrolments.</returns>
    public static Task<MoodleEnrolments> GetAsync(IMoodleRecordSource source)
        => source.RememberAsync("enrolments", ReadAsync);

    /// <summary>
    /// Gets the enrolments of a person in a course.
    /// </summary>
    /// <param name="courseId">The course in Moodle.</param>
    /// <param name="personId">The person in Moodle.</param>
    /// <returns>The enrolments.</returns>
    public IReadOnlyList<MoodleEnrolmentRow> Find(string courseId, string personId)
        => _rows.GetValueOrDefault((courseId, personId)) ?? [];

    /// <summary>
    /// Gets the course of an enrolment.
    /// </summary>
    /// <param name="enrolment">The enrolment.</param>
    /// <returns>The course in Moodle, or <see langword="null"/>.</returns>
    public string GetCourseId(MoodleRecord enrolment)
        => enrolment.Get("enrolid") is { } method ? _methods.GetValueOrDefault(method)?.Get("courseid") : null;

    private static async Task<MoodleEnrolments> ReadAsync(IMoodleRecordSource source)
    {
        var enrolments = new MoodleEnrolments();

        await foreach (var method in source.ReadAsync(MoodleTables.EnrolmentMethods))
        {
            enrolments._methods.TryAdd(method.Id, method);
        }

        await foreach (var row in source.ReadAsync(MoodleTables.Enrolments))
        {
            if (enrolments._methods.GetValueOrDefault(row.Get("enrolid") ?? string.Empty) is not { } method || row.Get("userid") is not { } personId)
            {
                continue;
            }

            var key = (method.Get("courseid"), personId);

            if (!enrolments._rows.TryGetValue(key, out var rows))
            {
                enrolments._rows[key] = rows = [];
            }

            rows.Add(new MoodleEnrolmentRow(
                row.Id,
                method.Get("enrol") == CohortMethod ? method.Get("customint1") : null,
                row.GetNumber("status") == 0 && method.GetNumber("status") == 0,
                row.GetTimeUtc("timestart"),
                row.GetTimeUtc("timeend"),
                row.GetTimeUtc("timestart") ?? row.GetTimeUtc("timecreated") ?? row.GetTimeUtc("timemodified")));
        }

        return enrolments;
    }
}
