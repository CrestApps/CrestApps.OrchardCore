using System.Globalization;
using System.Text.Json;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Scheduling.Core.Services;
using CrestApps.OrchardCore.Scheduling.Models;
using CrestApps.OrchardCore.Scheduling.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Scheduling.AI;

/// <summary>
/// Finds open times for an appointment type.
/// </summary>
public sealed class FindAppointmentSlotsTool : SchedulingAIToolBase
{
    /// <summary>
    /// The tool's name.
    /// </summary>
    public const string ToolName = "findAppointmentSlots";

    private static readonly JsonElement _schema = Schema("""
    {
      "type": "object",
      "properties": {
        "appointmentTypeId": { "type": "string" },
        "from": { "type": "string", "description": "The first day or time, as yyyy-MM-dd or yyyy-MM-ddTHH:mm in the site's time zone." },
        "to": { "type": "string", "description": "The last day, or the latest time it may start, in the same form; a day counts to its end. The same time as from asks whether that time is open. At most 14 days after from." }
      },
      "required": ["appointmentTypeId", "from", "to"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc />
    public override string Name => ToolName;

    /// <inheritdoc />
    public override string Description => "Finds open times for a kind of appointment, or tells whether one time is open. Offer the customer two or three of them. When nothing is open then, it gives the next open times.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc />
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        var type = await FindTypeAsync(arguments.Services, Read(arguments, "appointmentTypeId"), await ManagesAppointmentsAsync(arguments.Services));

        if (type is null)
        {
            return "Give the id of a kind of appointment that can be booked, from listAppointmentTypes.";
        }

        if (await ReadTimeAsync(arguments.Services, Read(arguments, "from"), endOfDay: false) is not { } from ||
            await ReadTimeAsync(arguments.Services, Read(arguments, "to"), endOfDay: true) is not { } to)
        {
            return "Give from and to as days (yyyy-MM-dd) or times (yyyy-MM-ddTHH:mm) in the site's time zone.";
        }

        if (from.Year >= DateTime.MaxValue.Year)
        {
            return "No time is open that far ahead. Give an earlier day.";
        }

        if (to < from)
        {
            return "Give a to that is not before from.";
        }

        // Fourteen days after the first one, that last day included.
        var latest = from.Date.AddDays(15);
        to = to > latest ? latest : to;

        // A time is the latest start, so what starts then has to fit too.
        if (Read(arguments, "to").Contains('T', StringComparison.OrdinalIgnoreCase))
        {
            to = to.AddMinutes(type.DurationMinutes);
        }

        var result = await FindAsync(arguments.Services, type, from, to, 20, cancellationToken);

        if (result.Count == 0)
        {
            var next = await FindAsync(arguments.Services, type, from, latest, 5, cancellationToken);

            return next.Count == 0
                ? "No time is open then, nor in the 14 days after from."
                : JsonSerializer.Serialize(new { message = "No time is open then. These are the next open times.", next }, JsonOptions);
        }

        return JsonSerializer.Serialize(result, JsonOptions);
    }

    private static async Task<List<object>> FindAsync(IServiceProvider services, AppointmentType type, DateTime from, DateTime to, int maxResults, CancellationToken cancellationToken)
    {
        var slots = await services.GetRequiredService<ISchedulingAvailabilityService>().FindSlotsAsync(type, from, to, maxResults: maxResults, cancellationToken: cancellationToken);
        var result = new List<object>();

        foreach (var slot in slots)
        {
            result.Add(new { start = await LocalAsync(services, slot.StartUtc), startUtc = slot.StartUtc.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture) });
        }

        return result;
    }
}
