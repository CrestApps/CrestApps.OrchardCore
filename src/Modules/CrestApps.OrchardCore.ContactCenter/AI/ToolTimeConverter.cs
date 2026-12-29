using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CrestApps.OrchardCore.ContactCenter.AI;

/// <summary>
/// Writes every time in a tool's answer in the time zone of the person who asks, with its offset, so a record handed to the
/// model as it was read never shows a UTC time.
/// </summary>
internal sealed class ToolTimeConverter : JsonConverter<DateTime>
{
    private readonly ToolClock _times;

    /// <summary>
    /// Initializes a new instance of the <see cref="ToolTimeConverter"/> class.
    /// </summary>
    /// <param name="times">The clock of the person who asks.</param>
    public ToolTimeConverter(ToolClock times)
    {
        _times = times;
    }

    /// <inheritdoc />
    public override DateTime Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        => reader.GetDateTimeOffset().UtcDateTime;

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, DateTime value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);

        if (value == default)
        {
            writer.WriteNullValue();

            return;
        }

        writer.WriteStringValue(_times.ToLocal(value).ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture));
    }
}
