using System.Globalization;

namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Services;

/// <summary>
/// A row of a data set, read by field name.
/// </summary>
internal sealed class KpiRow
{
    private readonly IReadOnlyDictionary<string, int> _fields;
    private readonly IReadOnlyList<object> _values;

    public KpiRow(IReadOnlyDictionary<string, int> fields, IReadOnlyList<object> values)
    {
        _fields = fields;
        _values = values;
    }

    public string Text(string field)
        => Value(field) switch
        {
            null => null,
            string text => text,
            IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
            var other => other.ToString(),
        };

    public decimal? Decimal(string field)
        => Value(field) switch
        {
            null => null,
            decimal value => value,
            double value => (decimal)value,
            float value => (decimal)value,
            long value => value,
            int value => value,
            string text when decimal.TryParse(text, NumberStyles.Any, CultureInfo.InvariantCulture, out var parsed) => parsed,
            _ => null,
        };

    public bool Flag(string field)
        => Value(field) switch
        {
            bool value => value,
            string text => bool.TryParse(text, out var parsed) && parsed,
            _ => false,
        };

    public long Long(string field)
        => (long)Math.Round(Decimal(field) ?? 0);

    public DateTime? Utc(string field)
        => Value(field) switch
        {
            DateTime value => DateTime.SpecifyKind(value, DateTimeKind.Utc),
            DateTimeOffset value => value.UtcDateTime,
            string text when DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var parsed) => parsed,
            _ => null,
        };

    public DateOnly? Date(string field)
        => Value(field) switch
        {
            DateOnly value => value,
            DateTime value => DateOnly.FromDateTime(value),
            DateTimeOffset value => DateOnly.FromDateTime(value.DateTime),
            string text when DateOnly.TryParse(text, CultureInfo.InvariantCulture, out var parsed) => parsed,
            _ => null,
        };

    private object Value(string field)
        => _fields.TryGetValue(field, out var index) && index < _values.Count ? _values[index] : null;
}
