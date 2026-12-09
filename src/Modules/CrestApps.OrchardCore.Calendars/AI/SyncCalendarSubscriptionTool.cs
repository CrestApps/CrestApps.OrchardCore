using System.Security.Claims;
using System.Text.Json;
using CrestApps.Core;
using CrestApps.OrchardCore.Calendars.Core.External;
using CrestApps.OrchardCore.Calendars.Models;
using CrestApps.OrchardCore.Calendars.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Calendars.AI;

/// <summary>
/// Syncs a calendar with the outside calendar it is connected to now, instead of waiting for the next scheduled run.
/// </summary>
internal sealed class SyncCalendarSubscriptionTool : CalendarAIToolBase
{
    /// <summary>
    /// The tool's name.
    /// </summary>
    public const string ToolName = "syncCalendarSubscription";

    private static readonly JsonElement _schema = Schema("""
    {
      "type": "object",
      "properties": {
        "calendarId": { "type": "string", "description": "The calendar's ID." }
      },
      "required": ["calendarId"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc />
    public override string Name => ToolName;

    /// <inheritdoc />
    public override string Description => "Syncs a calendar connected to an outside calendar now, instead of waiting, and says how many events were added, changed and removed, or why it failed. Only someone who manages the calendar can.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var (calendar, level) = await CalendarToolSupport.FindCalendarAsync(services, user, Read(arguments, "calendarId"), cancellationToken);

        if (calendar is null)
        {
            return CalendarToolSupport.CalendarNotFound;
        }

        if (level < CalendarAccessLevel.Manage)
        {
            return "Nothing was synced: only someone who manages the calendar can sync it.";
        }

        if (!CalendarSubscriptionRules.Supports(calendar, services.GetRequiredService<ICalendarTypeManager>()) ||
            !calendar.TryGet<CalendarSubscription>(out var subscription) ||
            !subscription.Enabled)
        {
            return "Nothing was synced: the calendar isn't connected to an outside calendar, or its syncing is off. Use setCalendarSubscription to connect it.";
        }

        var result = await services.GetRequiredService<CalendarSyncService>().SyncAsync(calendar, cancellationToken);
        var after = calendar.TryGet<CalendarSubscription>(out var saved) ? saved : subscription;

        if (result is null)
        {
            return CalendarToolSupport.Json(new
            {
                calendarId = calendar.ItemId,
                calendar = calendar.Name,
                synced = false,
                error = CalendarToolResults.ScrubAddress(after.LastError, after.Url),
                needsReconnect = after.NeedsReconnect,
                note = after.NeedsReconnect
                    ? "The outside calendar refused access. Syncing is paused until the calendar's manager reconnects it on the Subscription card."
                    : "The sync failed; it is tried again on the calendar's schedule.",
            });
        }

        return CalendarToolSupport.Json(new
        {
            calendarId = calendar.ItemId,
            calendar = calendar.Name,
            synced = true,
            added = result.Created,
            changed = result.Updated,
            removed = result.Removed,
            unchanged = result.Unchanged,
            conflicts = result.Conflicts,
            refused = result.Errors.Count,
            errors = result.Errors.Take(10).Select(error => CalendarToolResults.ScrubAddress(error, after.Url)).ToList(),
            lastSynced = await CalendarToolSupport.ToLocalAsync(services, after.LastSyncedUtc, calendar.TimeZoneId),
        });
    }
}
