using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Services;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Grades;

/// <summary>
/// Works out the course grades of Moodle again the way this site does, before anything is written.
/// </summary>
internal sealed class MoodleGradeComparer
{
    // Weights have two decimals here, so less than this says nothing about the method.
    private const decimal Tolerance = 0.05m;

    private readonly Dictionary<string, List<MoodleCourseGrades>> _grades = new(StringComparer.Ordinal);

    private MoodleGradeComparer()
    {
    }

    /// <summary>
    /// Reads the grades once per source.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <returns>The comparer.</returns>
    public static Task<MoodleGradeComparer> GetAsync(IMoodleRecordSource source)
        => source.RememberAsync("grades", ReadAsync);

    /// <summary>
    /// Compares the grades of a course.
    /// </summary>
    /// <param name="courseId">The course in Moodle.</param>
    /// <param name="plan">How the course is graded here.</param>
    /// <param name="brought">The items that are there here.</param>
    /// <returns>The difference.</returns>
    public MoodleGradeDifference Compare(string courseId, MoodleGradePlan plan, IReadOnlySet<string> brought)
    {
        var course = new ContentItem { ContentItemId = courseId };
        course.Alter<CoursePart>(part => part.GradeCategories = plan.Categories);

        var items = plan.Items.Where(pair => brought.Contains(pair.Key)).ToList();
        var outline = new CourseOutline
        {
            Course = course,
            Entries =
            [
                .. items.Select(pair => new CourseOutlineEntry
                {
                    Item = new ContentItem { ContentItemId = pair.Key },
                    Part = new CourseItemPart { Gradable = true, Weight = pair.Value.Weight, GradeCategoryId = pair.Value.CategoryId },
                }),
            ],
        };
        var people = 0;
        var overridden = 0;
        var missing = 0;
        decimal largest = 0;

        foreach (var grades in _grades.GetValueOrDefault(courseId) ?? [])
        {
            if (grades.Course is not { } theirs)
            {
                continue;
            }

            var progress = new EnrollmentProgress { Items = [.. grades.Items.Select(pair => new CourseItemProgress { ContentItemId = pair.Key, Score = pair.Value })] };
            var difference = Math.Abs(theirs - (CourseGradeCalculator.Compute(outline, progress) ?? 0));

            if (difference <= Tolerance)
            {
                continue;
            }

            people++;
            largest = Math.Max(largest, difference);

            if (grades.IsOverridden)
            {
                overridden++;
            }
            else if (items.Exists(pair => pair.Value.Weight > 0 && !grades.Items.ContainsKey(pair.Key)))
            {
                missing++;
            }
        }

        return new MoodleGradeDifference(people, largest, overridden, missing);
    }

    private static async Task<MoodleGradeComparer> ReadAsync(IMoodleRecordSource source)
    {
        var books = await MoodleGradeBooks.GetAsync(source);
        var comparer = new MoodleGradeComparer();
        var people = new Dictionary<(string CourseId, string PersonId), MoodleCourseGrades>();

        await foreach (var record in source.ReadAsync(MoodleTables.Grades))
        {
            if (books.Find(record.Get("itemid")) is not { CourseId: not null, IsCategory: false } item || record.Get("userid") is not { } personId || MoodleGrades.GetPercent(item, record) is not { } percent)
            {
                continue;
            }

            if (!people.TryGetValue((item.CourseId, personId), out var grades))
            {
                people[(item.CourseId, personId)] = grades = new MoodleCourseGrades();
                (comparer._grades.TryGetValue(item.CourseId, out var course) ? course : comparer._grades[item.CourseId] = []).Add(grades);
            }

            if (item.IsCourse)
            {
                grades.Course = percent;
                grades.IsOverridden = MoodleGrades.IsOverridden(record);
            }
            else
            {
                grades.Items[item.Id] = percent;
            }
        }

        return comparer;
    }
}
