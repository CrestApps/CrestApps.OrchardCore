using System.Globalization;

namespace CrestApps.OrchardCore.ReferenceCompany;

/// <summary>
/// A row of a source table.
/// </summary>
public sealed class ReferenceRow
{
    private readonly string _table;
    private readonly IReadOnlyDictionary<string, string> _values;

    internal ReferenceRow(string table, IReadOnlyDictionary<string, string> values)
    {
        _table = table;
        _values = values;
    }

    /// <summary>
    /// Gets the row's key, the value of its <c>key</c> column.
    /// </summary>
    public string Key => this["key"];

    /// <summary>
    /// Gets the values by column.
    /// </summary>
    public IReadOnlyDictionary<string, string> Values => _values;

    /// <summary>
    /// Gets a cell, or <see langword="null"/> when it is empty. A column the table does not have is an error.
    /// </summary>
    /// <param name="column">The column.</param>
    public string this[string column]
        => !_values.TryGetValue(column, out var value)
            ? throw new InvalidOperationException($"The table '{_table}' has no column '{column}'.")
            : value.Length == 0 ? null : value;

    /// <summary>
    /// Reads a cell as an amount or a quantity.
    /// </summary>
    /// <param name="column">The column.</param>
    /// <returns>The number; zero when the cell is empty.</returns>
    public decimal Number(string column)
        => NumberOrNull(column) ?? 0m;

    /// <summary>
    /// Reads a cell as an amount or a quantity.
    /// </summary>
    /// <param name="column">The column.</param>
    /// <returns>The number, or <see langword="null"/> when the cell is empty.</returns>
    public decimal? NumberOrNull(string column)
        => this[column] is { } value ? Parse(column, value, text => decimal.Parse(text, NumberStyles.Number, CultureInfo.InvariantCulture)) : null;

    /// <summary>
    /// Reads a cell as a whole number.
    /// </summary>
    /// <param name="column">The column.</param>
    /// <returns>The number; zero when the cell is empty.</returns>
    public int Integer(string column)
        => this[column] is { } value ? Parse(column, value, text => int.Parse(text, NumberStyles.Integer, CultureInfo.InvariantCulture)) : 0;

    /// <summary>
    /// Reads a cell as a date, written as <c>2026-12-07</c>.
    /// </summary>
    /// <param name="column">The column.</param>
    /// <returns>The date, or <see langword="null"/> when the cell is empty.</returns>
    public DateOnly? Date(string column)
        => this[column] is { } value ? Parse(column, value, text => DateOnly.ParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture)) : null;

    /// <summary>
    /// Reads a cell as a local date and time, written as <c>2026-12-07 09:00</c>.
    /// </summary>
    /// <param name="column">The column.</param>
    /// <returns>The time in the company's time zone, or <see langword="null"/> when the cell is empty.</returns>
    public DateTime? Time(string column)
        => this[column] is { } value ? Parse(column, value, text => DateTime.ParseExact(text, "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)) : null;

    /// <summary>
    /// Whether a cell says <c>yes</c>.
    /// </summary>
    /// <param name="column">The column.</param>
    /// <returns><see langword="true"/> for <c>yes</c>; <see langword="false"/> for <c>no</c> or an empty cell.</returns>
    public bool Flag(string column)
        => this[column] switch
        {
            null or "no" => false,
            "yes" => true,
            var value => throw new InvalidOperationException($"'{value}' in the column '{column}' of the table '{_table}' is neither yes nor no."),
        };

    /// <summary>
    /// Gets a value that names a row of another table, such as <c>contacts:northwest-clinic-billing</c>.
    /// </summary>
    /// <param name="column">The name of the column.</param>
    /// <returns>The name of the table and the key of the row.</returns>
    public (string Table, string Key) Record(string column)
    {
        var parts = this[column].Split(':');

        return (parts[0], parts[1]);
    }

    /// <summary>
    /// Reads a cell as a list, with its values apart by a semicolon.
    /// </summary>
    /// <param name="column">The column.</param>
    /// <returns>The values.</returns>
    public IReadOnlyList<string> List(string column)
        => this[column]?.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries) ?? [];

    private T Parse<T>(string column, string value, Func<string, T> parse)
    {
        try
        {
            return parse(value);
        }
        catch (FormatException exception)
        {
            throw new InvalidOperationException($"'{value}' in the column '{column}' of the table '{_table}' can't be read.", exception);
        }
    }
}
