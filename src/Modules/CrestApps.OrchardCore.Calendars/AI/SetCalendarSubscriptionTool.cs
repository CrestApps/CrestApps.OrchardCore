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
/// Connects a calendar to an outside calendar, changes how it syncs, or disconnects it, with the rules of the calendar's
/// Subscription card. The subscription address is never returned: a private one is typed on the card.
/// </summary>
internal sealed class SetCalendarSubscriptionTool : CalendarAIToolBase
{
    /// <summary>
    /// The tool's name.
    /// </summary>
    public const string ToolName = "setCalendarSubscription";

    private static readonly JsonElement _schema = Schema("""
    {
      "type": "object",
      "properties": {
        "calendarId": { "type": "string", "description": "The calendar's ID." },
        "action": { "type": "string", "enum": ["connect", "disconnect"], "description": "connect (the default) connects the calendar or changes its subscription; disconnect stops syncing and forgets the address. Events already copied stay." },
        "provider": { "type": "string", "description": "The provider's name, as getCalendar lists them under availableProviders; ics, an address that ends in .ics, is the default." },
        "url": { "type": "string", "description": "For a provider that uses an address: a public https://, http:// or webcal:// address. A private address, one with a key or token in it, is typed on the calendar's Subscription card, never in the chat. Left out, the stored address is kept." },
        "intervalMinutes": { "type": "integer", "minimum": 5, "maximum": 10080, "description": "How often to sync, in minutes." },
        "twoWay": { "type": "boolean", "description": "Whether changes made here are written back; only providers that can write back do." },
        "conflictPolicy": { "type": "string", "enum": ["ExternalWins", "LocalWins"], "description": "Which copy wins an event changed on both sides." },
        "enabled": { "type": "boolean", "description": "Whether syncing runs; true when left out." }
      },
      "required": ["calendarId"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc />
    public override string Name => ToolName;

    /// <inheritdoc />
    public override string Description => "Connects a calendar to an outside calendar (provider, public address, how often to sync, two-way, which copy wins, on or off), changes that, or disconnects it. Fields left out keep their value. Only someone who manages the calendar can. The address is never returned; a private address is typed on the calendar's Subscription card.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var action = Read(arguments, "action")?.ToLowerInvariant() ?? "connect";

        if (action is not ("connect" or "disconnect"))
        {
            return "Nothing was changed: action must be connect or disconnect.";
        }

        var (calendar, level) = await CalendarToolSupport.FindCalendarAsync(services, user, Read(arguments, "calendarId"), cancellationToken);

        if (calendar is null)
        {
            return CalendarToolSupport.CalendarNotFound;
        }

        if (level < CalendarAccessLevel.Manage)
        {
            return "Nothing was changed: only someone who manages the calendar can change its subscription.";
        }

        var syncService = services.GetRequiredService<CalendarSyncService>();

        if (!CalendarSubscriptionRules.Supports(calendar, services.GetRequiredService<ICalendarTypeManager>()))
        {
            return "Nothing was changed: this calendar can't be connected to an outside calendar (a module manages it, or its type doesn't sync).";
        }

        var current = calendar.TryGet<CalendarSubscription>(out var stored) ? stored : null;
        var policyText = Read(arguments, "conflictPolicy");
        var policy = current?.ConflictPolicy ?? CalendarSyncConflictPolicy.ExternalWins;

        if (policyText is not null && (!Enum.TryParse(policyText, ignoreCase: true, out policy) || !Enum.IsDefined(policy)))
        {
            return "Nothing was changed: conflictPolicy must be ExternalWins or LocalWins.";
        }

        var providerName = Read(arguments, "provider") ?? current?.Provider ?? CalendarSyncService.DefaultProvider;
        var provider = syncService.FindProvider(providerName);
        var interval = CalendarToolSupport.ReadInt(arguments, "intervalMinutes") ?? current?.IntervalMinutes ?? 60;
        var twoWay = CalendarToolSupport.ReadBool(arguments, "twoWay") ?? current?.TwoWay ?? false;
        string url;
        bool enabled;

        if (action == "disconnect")
        {
            url = null;
            enabled = false;
            twoWay = false;
        }
        else
        {
            if (provider is null)
            {
                return $"Nothing was changed: the provider '{providerName}' is not available. Available providers: {string.Join(", ", syncService.ListProviders().Select(item => item.Name))}.";
            }

            url = CalendarSubscriptionRules.NormalizeAddress(provider, Read(arguments, "url") ?? (string.Equals(current?.Provider, provider.Name, StringComparison.OrdinalIgnoreCase) ? current?.Url : null));
            enabled = CalendarToolSupport.ReadBool(arguments, "enabled") ?? true;

            if (provider.UsesAddress && url is null && enabled)
            {
                return "Nothing was changed: give the outside calendar's public address, or have the calendar's manager type a private address on the calendar's Subscription card.";
            }

            if (CalendarSubscriptionRules.Check(provider, url, enabled).HasFlag(CalendarSubscriptionProblem.AddressScheme))
            {
                return "Nothing was changed: the address must start with https://, http:// or webcal://.";
            }
        }

        var previous = current is null ? null : JsonSerializer.Serialize(current);
        var subscription = CalendarSubscriptionRules.Apply(calendar, providerName, provider, url, interval, twoWay, policy, enabled);
        var result = await services.GetRequiredService<ICalendarService>().UpdateAsync(calendar, new CalendarChangeOptions { Actor = CalendarUser.GetId(user) }, cancellationToken);

        if (!result.Succeeded)
        {
            if (previous is null)
            {
                calendar.Remove<CalendarSubscription>();
            }
            else
            {
                calendar.Put(JsonSerializer.Deserialize<CalendarSubscription>(previous));
            }

            return "Nothing was changed: " + CalendarToolSupport.Describe(result.Errors);
        }

        var notes = new List<string>();

        if (action == "disconnect")
        {
            notes.Add("The calendar is no longer connected. The events already copied stay on it.");
        }
        else
        {
            if (enabled && !subscription.Enabled)
            {
                notes.Add("Saved but not syncing yet: the provider needs its account connected on the calendar's Subscription card.");
            }

            if (twoWay && !subscription.TwoWay)
            {
                notes.Add("This provider can't write changes back, so the calendar is a read-only copy.");
            }

            if (subscription.Enabled)
            {
                notes.Add("It syncs on its own schedule; syncCalendarSubscription syncs it now.");
            }
        }

        return CalendarToolSupport.Json(new
        {
            calendarId = calendar.ItemId,
            calendar = calendar.Name,
            subscription = await CalendarToolResults.DescribeSubscriptionAsync(services, calendar),
            note = string.Join(" ", notes),
        });
    }
}
