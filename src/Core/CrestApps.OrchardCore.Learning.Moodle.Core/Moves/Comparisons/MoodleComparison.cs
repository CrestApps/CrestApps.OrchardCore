using System.Globalization;
using CrestApps.OrchardCore.ContentTransfer.Ledger;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Comparisons;

/// <summary>
/// Puts the values of a record in Moodle next to those here. A date is written in the time zone of the site, so a person
/// reads the same one everywhere.
/// </summary>
public sealed class MoodleComparison
{
    /// <summary>
    /// How much two percentages may differ by, as Moodle keeps points with five decimals.
    /// </summary>
    public const decimal Tolerance = 0.01m;

    /// <summary>
    /// The format of a date.
    /// </summary>
    public const string DateFormat = "yyyy-MM-ddTHH:mm:ss";

    /// <summary>
    /// How a day without a time is kept.
    /// </summary>
    public const string DayFormat = "yyyy-MM-dd";

    private readonly IClock _clock;
    private readonly ITimeZone _timeZone;
    private readonly List<string> _values = [];

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleComparison"/> class.
    /// </summary>
    /// <param name="clock">The clock.</param>
    /// <param name="timeZone">The time zone of the site.</param>
    public MoodleComparison(
        IClock clock,
        ITimeZone timeZone)
    {
        _clock = clock;
        _timeZone = timeZone;
    }

    /// <summary>
    /// Gets whether a value differs.
    /// </summary>
    public bool Differs { get; private set; }

    /// <summary>
    /// Compares two texts. Nothing and an empty text are the same.
    /// </summary>
    /// <param name="field">One of <see cref="MoodleComparedFields"/>.</param>
    /// <param name="inMoodle">The text in Moodle.</param>
    /// <param name="here">The text here.</param>
    /// <param name="comparison">How to compare them.</param>
    /// <returns>This comparison.</returns>
    public MoodleComparison Text(string field, string inMoodle, string here, StringComparison comparison = StringComparison.Ordinal)
    {
        inMoodle = inMoodle?.Trim() ?? string.Empty;
        here = here?.Trim() ?? string.Empty;

        return Add(field, inMoodle, here, string.Equals(inMoodle, here, comparison));
    }

    /// <summary>
    /// Compares two dates to the second, which is all Moodle keeps.
    /// </summary>
    /// <param name="field">One of <see cref="MoodleComparedFields"/>.</param>
    /// <param name="inMoodle">The date in Moodle, in UTC.</param>
    /// <param name="here">The date here, in UTC.</param>
    /// <returns>This comparison.</returns>
    public MoodleComparison Date(string field, DateTime? inMoodle, DateTime? here)
        => Add(field, Format(inMoodle), Format(here), inMoodle is null == here is null && Math.Abs(((inMoodle ?? default) - (here ?? default)).TotalSeconds) < 1);

    /// <summary>
    /// Compares two percentages.
    /// </summary>
    /// <param name="field">One of <see cref="MoodleComparedFields"/>.</param>
    /// <param name="inMoodle">The percentage in Moodle.</param>
    /// <param name="here">The percentage here.</param>
    /// <returns>This comparison.</returns>
    public MoodleComparison Percent(string field, decimal? inMoodle, decimal? here)
        => Add(field, Format(inMoodle), Format(here), inMoodle is null == here is null && Math.Abs((inMoodle ?? 0) - (here ?? 0)) < Tolerance);

    /// <summary>
    /// Compares whether something is so.
    /// </summary>
    /// <param name="field">One of <see cref="MoodleComparedFields"/>.</param>
    /// <param name="inMoodle">Whether it is in Moodle.</param>
    /// <param name="here">Whether it is here.</param>
    /// <returns>This comparison.</returns>
    public MoodleComparison Flag(string field, bool inMoodle, bool here)
        => Text(field, inMoodle ? MoodleComparedValues.Yes : MoodleComparedValues.No, here ? MoodleComparedValues.Yes : MoodleComparedValues.No);

    /// <summary>
    /// Writes what was found on the plan of the record.
    /// </summary>
    /// <param name="plan">The plan.</param>
    public void Settle(MoodleCarryPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);

        plan.Settle(
            Differs ? ImportOutcome.Conflict : ImportOutcome.Unchanged,
            Differs ? MoodleComparisonReasons.Different : MoodleComparisonReasons.Same,
            [.. _values]);
    }

    private MoodleComparison Add(string field, string inMoodle, string here, bool isSame)
    {
        _values.AddRange([field, inMoodle, here]);
        Differs |= !isSame;

        return this;
    }

    private string Format(DateTime? date)
        => date is { } value
            ? _clock.ConvertToTimeZone(new DateTimeOffset(DateTime.SpecifyKind(value, DateTimeKind.Utc)), _timeZone).ToString(DateFormat, CultureInfo.InvariantCulture)
            : string.Empty;

    private static string Format(decimal? percent)
        => percent?.ToString("0.#####", CultureInfo.InvariantCulture) ?? string.Empty;
}
