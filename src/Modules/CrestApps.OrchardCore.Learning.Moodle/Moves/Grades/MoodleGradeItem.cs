namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Grades;

/// <summary>
/// Something Moodle gives a grade for: an activity, a category, the course, or an item a teacher added by hand.
/// </summary>
internal sealed record MoodleGradeItem
{
    private const string Course = "course";
    private const string Category = "category";
    private const string Manual = "manual";
    private const int NumberType = 1;
    private const int ScaleType = 2;

    /// <summary>
    /// Gets the item in Moodle.
    /// </summary>
    public required string Id { get; init; }

    /// <summary>
    /// Gets the course in Moodle.
    /// </summary>
    public string CourseId { get; init; }

    /// <summary>
    /// Gets what it is: a course, a category, an activity (<c>mod</c>) or a manual item.
    /// </summary>
    public string Type { get; init; }

    /// <summary>
    /// Gets the category it is in. For the grade of a category or a course this is that category itself.
    /// </summary>
    public string CategoryId { get; init; }

    /// <summary>
    /// Gets the activity, or <see langword="null"/>.
    /// </summary>
    public string ActivityId { get; init; }

    /// <summary>
    /// Gets which grade of the activity it is. The first one is 0.
    /// </summary>
    public long Number { get; init; }

    /// <summary>
    /// Gets the name.
    /// </summary>
    public string Name { get; init; }

    /// <summary>
    /// Gets how it is graded: with points, with a scale, with text or not at all.
    /// </summary>
    public long GradeType { get; init; }

    /// <summary>
    /// Gets the fewest points.
    /// </summary>
    public decimal Minimum { get; init; }

    /// <summary>
    /// Gets the most points.
    /// </summary>
    public decimal Maximum { get; init; }

    /// <summary>
    /// Gets the points to pass, or 0.
    /// </summary>
    public decimal PassPoints { get; init; }

    /// <summary>
    /// Gets its weight, or whether it is extra credit, depending on the method of its category.
    /// </summary>
    public decimal Coefficient { get; init; }

    /// <summary>
    /// Gets its share of a category that adds points up.
    /// </summary>
    public decimal Share { get; init; }

    /// <summary>
    /// Gets whether a teacher set the share.
    /// </summary>
    public bool IsShareSet { get; init; }

    /// <summary>
    /// Gets whether a formula gives the grade.
    /// </summary>
    public bool HasFormula { get; init; }

    /// <summary>
    /// Gets whether it is the grade of the course.
    /// </summary>
    public bool IsCourse
        => Type == Course;

    /// <summary>
    /// Gets whether it is the grade of a category.
    /// </summary>
    public bool IsCategory
        => Type == Category;

    /// <summary>
    /// Gets whether a teacher added it by hand, without an activity.
    /// </summary>
    public bool IsManual
        => Type == Manual;

    /// <summary>
    /// Gets whether its grades are numbers.
    /// </summary>
    public bool HasPoints
        => GradeType is NumberType or ScaleType && Maximum > Minimum;

    /// <summary>
    /// Gets whether it is graded with a scale of words.
    /// </summary>
    public bool IsScale
        => GradeType == ScaleType;

    /// <summary>
    /// Gets the percentage to pass, or <see langword="null"/>.
    /// </summary>
    public decimal? PassPercent
        => HasPoints && PassPoints > Minimum ? ToPercent(PassPoints, Minimum, Maximum) : null;

    /// <summary>
    /// Gets a grade as the percentage Moodle shows.
    /// </summary>
    /// <param name="points">The points.</param>
    /// <param name="minimum">The fewest points at the time.</param>
    /// <param name="maximum">The most points at the time.</param>
    /// <returns>The percentage, with two decimals, or <see langword="null"/> when it can't have one.</returns>
    public static decimal? ToPercent(decimal? points, decimal minimum, decimal maximum)
        => points is { } value && maximum > minimum ? Math.Round((value - minimum) / (maximum - minimum) * 100, 2, MidpointRounding.AwayFromZero) : null;
}
