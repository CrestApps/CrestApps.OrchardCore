namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Grades;

/// <summary>
/// The ways Moodle has to work out the grade of a category, as its table <c>grade_categories</c> keeps them.
/// </summary>
internal static class MoodleGradeMethods
{
    /// <summary>
    /// The mean of the grades.
    /// </summary>
    public const int Mean = 0;

    /// <summary>
    /// The median of the grades.
    /// </summary>
    public const int Median = 2;

    /// <summary>
    /// The lowest grade.
    /// </summary>
    public const int Lowest = 4;

    /// <summary>
    /// The highest grade.
    /// </summary>
    public const int Highest = 6;

    /// <summary>
    /// The grade that is given most often.
    /// </summary>
    public const int Mode = 8;

    /// <summary>
    /// The mean with a weight for each grade.
    /// </summary>
    public const int WeightedMean = 10;

    /// <summary>
    /// The mean weighted by the points each grade can have.
    /// </summary>
    public const int SimpleWeightedMean = 11;

    /// <summary>
    /// The mean with extra credits.
    /// </summary>
    public const int MeanWithExtraCredits = 12;

    /// <summary>
    /// The sum of the points, which Moodle calls natural.
    /// </summary>
    public const int Natural = 13;
}
