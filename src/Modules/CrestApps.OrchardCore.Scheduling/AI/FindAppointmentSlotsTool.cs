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
        "to": { "type": "string", "description": "The last day or time, in the same form; a day counts to its end. At most 14 days after from." }
      },
      "required": ["appointmentTypeId", "from", "to"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc />
    public override string Name => ToolName;

    /// <inheritdoc />
    public override string Description => "Finds open times for a kind of appointment. Offer the customer two or three of them.";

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

        // Fourteen days after the first one, that last day included.
        var latest = from.AddDays(15);
        var slots = await arguments.Services.GetRequiredService<ISchedulingAvailabilityService>().FindSlotsAsync(type, from, to > latest ? latest : to, maxResults: 20, cancellationToken: cancellationToken);
        var result = new List<object>();

        foreach (var slot in slots)
        {
            result.Add(new { start = await LocalAsync(arguments.Services, slot.StartUtc), startUtc = slot.StartUtc.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture) });
        }

        return JsonSerializer.Serialize(result, JsonOptions);
    }
}
