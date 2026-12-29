using System.Globalization;
using System.Text.Json;
using CrestApps.OrchardCore.ContactCenter.Reports.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ContactCenter.AI;

/// <summary>
/// Writes the times of a tool's answer in the time zone of the person who asks, as the reports and the dashboard do, so the
/// assistant and the screens name the same time.
/// </summary>
internal sealed class ToolClock
{
    private readonly ReportTimeZone _zone;

    /// <summary>
    /// Initializes a new instance of the <see cref="ToolClock"/> class.
    /// </summary>
    /// <param name="zone">The time zone to write times in.</param>
    public ToolClock(ReportTimeZone zone)
    {
        ArgumentNullException.ThrowIfNull(zone);

        _zone = zone;
        JsonOptions = new JsonSerializerOptions(ContactCenterAIToolBase.JsonOptions)
        {
            PropertyNamingPolicy = new ToolJsonNamingPolicy(),
        };
        JsonOptions.Converters.Add(new ToolTimeConverter(this));
    }

    /// <summary>
    /// Gets the name of the time zone, such as <c>America/New_York</c>.
    /// </summary>
    public string TimeZone => _zone.Name;

    /// <summary>
    /// Gets the options that write an answer with every time in it in the time zone.
    /// </summary>
    public JsonSerializerOptions JsonOptions { get; }

    /// <summary>
    /// Creates the clock of the person who asks: their own time zone, or the site's.
    /// </summary>
    /// <param name="services">The services of the request.</param>
    /// <returns>The clock.</returns>
    public static async Task<ToolClock> ResolveAsync(IServiceProvider services)
        => new(await ReportTimeZone.ResolveAsync(services.GetRequiredService<ILocalClock>()));

    /// <summary>
    /// Converts a stored time to the time zone.
    /// </summary>
    /// <param name="value">The time. One with no kind is taken as UTC, since that is what is stored.</param>
    /// <returns>The local time with its offset.</returns>
    public DateTimeOffset ToLocal(DateTime value)
    {
        // A time read from an index row has no kind. Only a time that says it is the server's local time is converted.
        var utc = value.Kind == DateTimeKind.Local ? value.ToUniversalTime() : DateTime.SpecifyKind(value, DateTimeKind.Utc);

        return TimeZoneInfo.ConvertTime(new DateTimeOffset(utc), _zone.Zone);
    }

    /// <summary>
    /// Writes a stored time for a sentence, to the second.
    /// </summary>
    /// <param name="value">The time.</param>
    /// <returns>The local date and time, or <see langword="null"/> when there is none.</returns>
    public string Format(DateTime? value)
        => value is { } time && time != default
            ? ToLocal(time).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)
            : null;
}
