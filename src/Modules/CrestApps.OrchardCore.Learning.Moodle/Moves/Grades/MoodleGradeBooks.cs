using CrestApps.OrchardCore.Learning.Moodle.Core.Records;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Grades;

/// <summary>
/// What is graded in each course of a source.
/// </summary>
internal sealed class MoodleGradeBooks
{
    private readonly Dictionary<string, MoodleGradeItem> _items = new(StringComparer.Ordinal);
    private ILookup<string, MoodleGradeItem> _byCourse;
    private ILookup<string, MoodleGradeCategory> _categories;

    private MoodleGradeBooks()
    {
    }

    /// <summary>
    /// Reads them once per source.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <returns>The grade books.</returns>
    public static Task<MoodleGradeBooks> GetAsync(IMoodleRecordSource source)
        => source.RememberAsync("gradebooks", ReadAsync);

    /// <summary>
    /// Finds something that is graded.
    /// </summary>
    /// <param name="id">The item in Moodle.</param>
    /// <returns>The item, or <see langword="null"/>.</returns>
    public MoodleGradeItem Find(string id)
        => id is null ? null : _items.GetValueOrDefault(id);

    /// <summary>
    /// Gets everything that is graded in a course, in the order Moodle shows it.
    /// </summary>
    /// <param name="courseId">The course in Moodle.</param>
    /// <returns>The items.</returns>
    public IEnumerable<MoodleGradeItem> GetItems(string courseId)
        => _byCourse[courseId];

    /// <summary>
    /// Gets the categories of a course.
    /// </summary>
    /// <param name="courseId">The course in Moodle.</param>
    /// <returns>The categories.</returns>
    public IEnumerable<MoodleGradeCategory> GetCategories(string courseId)
        => _categories[courseId];

    private static async Task<MoodleGradeBooks> ReadAsync(IMoodleRecordSource source)
    {
        var books = new MoodleGradeBooks();
        var categories = new List<(string CourseId, MoodleGradeCategory Category)>();
        var items = new List<(long Order, MoodleGradeItem Item)>();

        await foreach (var record in source.ReadAsync(MoodleTables.GradeCategories))
        {
            categories.Add((record.Get("courseid"), new MoodleGradeCategory(
                record.Id,
                record.Get("parent"),
                record.Get("fullname"),
                (int)record.GetNumber("aggregation"),
                (int)Math.Clamp(record.GetNumber("droplow"), 0, int.MaxValue),
                (int)Math.Clamp(record.GetNumber("keephigh"), 0, int.MaxValue))));
        }

        await foreach (var record in source.ReadAsync(MoodleTables.GradeItems))
        {
            var item = ToItem(record);

            if (books._items.TryAdd(item.Id, item))
            {
                items.Add((record.GetNumber("sortorder"), item));
            }
        }

        books._categories = categories.ToLookup(pair => pair.CourseId, pair => pair.Category, StringComparer.Ordinal);
        books._byCourse = items.OrderBy(pair => pair.Order).ToLookup(pair => pair.Item.CourseId, pair => pair.Item, StringComparer.Ordinal);

        return books;
    }

    private static MoodleGradeItem ToItem(MoodleRecord record)
    {
        var type = record.Get("itemtype");

        return new MoodleGradeItem
        {
            Id = record.Id,
            CourseId = record.Get("courseid"),
            Type = type,
            CategoryId = type is "course" or "category" ? record.Get("iteminstance") : record.Get("categoryid"),
            ActivityId = record.Get("coursemoduleid"),
            Number = record.GetNumber("itemnumber"),
            Name = record.Get("itemname"),
            GradeType = record.GetNumber("gradetype"),
            Minimum = record.GetDecimal("grademin") ?? 0,
            Maximum = record.GetDecimal("grademax") ?? 0,
            PassPoints = record.GetDecimal("gradepass") ?? 0,
            Coefficient = record.GetDecimal("aggregationcoef") ?? 0,
            Share = record.GetDecimal("aggregationcoef2") ?? 0,
            IsShareSet = record.GetFlag("weightoverride"),
            HasFormula = !string.IsNullOrWhiteSpace(record.Get("calculation")),
        };
    }
}
