using System.Globalization;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Records;

/// <summary>
/// One row of a Moodle table, whichever source it was read from. A column has the name and the value it has in Moodle's
/// database, as text.
/// </summary>
public sealed class MoodleRecord
{
    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleRecord"/> class.
    /// </summary>
    /// <param name="table">The table, one of <see cref="MoodleTables"/>.</param>
    /// <param name="id">The id of the row in Moodle.</param>
    /// <param name="values">The values by column.</param>
    public MoodleRecord(string table, string id, IReadOnlyDictionary<string, string> values)
    {
        ArgumentException.ThrowIfNullOrEmpty(table);
        ArgumentException.ThrowIfNullOrEmpty(id);
        ArgumentNullException.ThrowIfNull(values);

        Table = table;
        Id = id;
        Values = values;
    }

    /// <summary>
    /// Gets the table.
    /// </summary>
    public string Table { get; }

    /// <summary>
    /// Gets the id of the row in Moodle, the same whichever source it came from.
    /// </summary>
    public string Id { get; }

    /// <summary>
    /// Gets the values by column. A column without a value is not in it.
    /// </summary>
    public IReadOnlyDictionary<string, string> Values { get; }

    /// <summary>
    /// Gets the rows of other tables that belong to this one, such as the questions of a quiz attempt. Only a stage that
    /// reads rows together has them.
    /// </summary>
    public IReadOnlyList<MoodleRecord> Children { get; init; } = [];

    /// <summary>
    /// Gets a value.
    /// </summary>
    /// <param name="column">The column.</param>
    /// <returns>The value, or <see langword="null"/> when the row has none.</returns>
    public string Get(string column)
        => Values.TryGetValue(column, out var value) ? value : null;

    /// <summary>
    /// Gets a whole number.
    /// </summary>
    /// <param name="column">The column.</param>
    /// <returns>The number, zero when the row has none.</returns>
    public long GetNumber(string column)
        => long.TryParse(Get(column), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number) ? number : 0;

    /// <summary>
    /// Gets a decimal number, such as a grade.
    /// </summary>
    /// <param name="column">The column.</param>
    /// <returns>The number, or <see langword="null"/> when the row has none.</returns>
    public decimal? GetDecimal(string column)
        => decimal.TryParse(Get(column), NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : null;

    /// <summary>
    /// Gets whether a column is set to one, as Moodle writes yes.
    /// </summary>
    /// <param name="column">The column.</param>
    /// <returns><see langword="true"/> for yes.</returns>
    public bool GetFlag(string column)
        => GetNumber(column) == 1;

    /// <summary>
    /// Gets a time. Moodle keeps seconds since 1970, and zero for no time.
    /// </summary>
    /// <param name="column">The column.</param>
    /// <returns>The time in UTC, or <see langword="null"/>.</returns>
    public DateTime? GetTimeUtc(string column)
        => GetNumber(column) is > 0 and <= 253_402_300_799 and var seconds ? DateTimeOffset.FromUnixTimeSeconds(seconds).UtcDateTime : null;

    /// <summary>
    /// Gets the rows of one table that belong to this row.
    /// </summary>
    /// <param name="table">The table, one of <see cref="MoodleTables"/>.</param>
    /// <returns>The rows, in the order they were read.</returns>
    public IEnumerable<MoodleRecord> ChildrenOf(string table)
        => Children.Where(child => child.Table == table);

    /// <summary>
    /// Makes a copy of the row that has the rows of other tables with it.
    /// </summary>
    /// <param name="children">The rows that belong to this one.</param>
    /// <returns>The copy.</returns>
    public MoodleRecord With(IReadOnlyList<MoodleRecord> children)
        => new(Table, Id, Values) { Children = children };
}
