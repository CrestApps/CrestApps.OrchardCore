using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Calendars.Models;
using CrestApps.OrchardCore.Calendars.Services;
using OrchardCore.Recipes.Models;
using OrchardCore.Recipes.Services;

namespace CrestApps.OrchardCore.Calendars.Recipes;

/// <summary>
/// Imports calendars and their events: <c>{ "name": "Calendars", "Calendars": [ { ...calendar, "Events": [ ... ] } ] }</c>.
/// Calendars and events are matched by id, so running the step again updates them.
/// </summary>
internal sealed class CalendarsRecipeStep : NamedRecipeStepHandler
{
    // Enums are written by name, and read by name or number.
    private static readonly JsonSerializerOptions _jsonOptions = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private readonly ICalendarService _calendarService;
    private readonly ICalendarEventManager _eventManager;
    private readonly ICalendarCategoryService _categoryService;

    public CalendarsRecipeStep(
        ICalendarService calendarService,
        ICalendarEventManager eventManager,
        ICalendarCategoryService categoryService)
        : base(CalendarsConstants.RecipeStepName)
    {
        _calendarService = calendarService;
        _eventManager = eventManager;
        _categoryService = categoryService;
    }

    protected override async Task HandleAsync(RecipeExecutionContext context)
    {
        var options = new CalendarChangeOptions { Actor = "recipe", SkipConflictCheck = true, SendInvitations = false };

        // Categories first, so the events that use them find them.
        foreach (var node in (context.Step["Categories"] as JsonArray ?? []).OfType<JsonObject>())
        {
            var incoming = node.Deserialize<CalendarCategory>(_jsonOptions);

            if (incoming is null || string.IsNullOrWhiteSpace(incoming.Name))
            {
                context.Errors.Add("A category in the Calendars step has no name.");

                continue;
            }

            var category = (string.IsNullOrEmpty(incoming.ItemId) ? null : await _categoryService.FindByIdAsync(incoming.ItemId)) ?? incoming;

            category.Name = incoming.Name.Trim();
            category.Color = string.IsNullOrWhiteSpace(incoming.Color) ? category.Color ?? "#1971c2" : incoming.Color.Trim();
            category.OwnerId = string.IsNullOrWhiteSpace(incoming.OwnerId) ? null : incoming.OwnerId;

            await _categoryService.SaveAsync(category);
        }

        foreach (var node in ParentsFirst((context.Step["Calendars"] as JsonArray ?? []).OfType<JsonObject>()))
        {
            var events = node["Events"] as JsonArray;
            var data = node.DeepClone().AsObject();

            data.Remove("Events");

            var incoming = data.Deserialize<Calendar>(_jsonOptions);

            if (incoming is null || string.IsNullOrWhiteSpace(incoming.Type))
            {
                context.Errors.Add("A calendar in the Calendars step has no type.");

                continue;
            }

            var calendar = string.IsNullOrEmpty(incoming.ItemId) ? null : await _calendarService.FindByIdAsync(incoming.ItemId);
            CalendarResult<Calendar> result;

            if (calendar is null)
            {
                var created = await _calendarService.NewAsync(incoming.Type);

                if (created is null)
                {
                    context.Errors.Add($"The calendar type '{incoming.Type}' of '{incoming.Name}' is not enabled.");

                    continue;
                }

                Copy(incoming, created);
                created.ItemId = string.IsNullOrEmpty(incoming.ItemId) ? created.ItemId : incoming.ItemId;
                result = await _calendarService.CreateAsync(created, options);
            }
            else
            {
                Copy(incoming, calendar);
                result = await _calendarService.UpdateAsync(calendar, options);
            }

            if (!result.Succeeded)
            {
                context.Errors.Add($"{incoming.Name}: {string.Join(" ", result.Errors.Select(error => error.Message))}");

                continue;
            }

            foreach (var eventNode in (events ?? []).OfType<JsonObject>())
            {
                var incomingEvent = eventNode.Deserialize<CalendarEvent>(_jsonOptions);

                if (incomingEvent is null)
                {
                    continue;
                }

                incomingEvent.CalendarId = result.Value.ItemId;

                var existing = string.IsNullOrEmpty(incomingEvent.ItemId) ? null : await _eventManager.FindByIdAsync(incomingEvent.ItemId);
                var eventResult = existing is null
                    ? await _eventManager.CreateAsync(incomingEvent, options)
                    : await _eventManager.UpdateAsync(existing, target => CalendarEventEditor.CopyEditableFields(incomingEvent, target, includeRecurrence: true), options);

                if (!eventResult.Succeeded)
                {
                    context.Errors.Add($"{incomingEvent.Title}: {string.Join(" ", eventResult.Errors.Select(error => error.Message))}");
                }
            }
        }
    }

    // A calendar that is part of another one in the same step comes after it, so its parent exists when it is saved.
    private static List<JsonObject> ParentsFirst(IEnumerable<JsonObject> nodes)
    {
        var pending = nodes.ToList();
        var ordered = new List<JsonObject>(pending.Count);

        while (pending.Count > 0)
        {
            var waiting = pending
                .Select(node => GetString(node, "itemId"))
                .Where(id => !string.IsNullOrEmpty(id))
                .ToHashSet(StringComparer.Ordinal);

            var ready = pending.Where(node => GetString(node, "parentCalendarId") is not { Length: > 0 } parentId || !waiting.Contains(parentId) || parentId == GetString(node, "itemId")).ToList();

            // Parents that point at each other are left to the calendar service, which refuses them.
            if (ready.Count == 0)
            {
                ready = pending;
            }

            ordered.AddRange(ready);
            pending = pending.Except(ready).ToList();
        }

        return ordered;
    }

    // Members are read case-insensitively, as the step's deserialization reads them.
    private static string GetString(JsonObject node, string name)
    {
        foreach (var property in node)
        {
            if (string.Equals(property.Key, name, StringComparison.OrdinalIgnoreCase) && property.Value is JsonValue value && value.TryGetValue<string>(out var text))
            {
                return text;
            }
        }

        return null;
    }

    private static void Copy(Calendar source, Calendar target)
    {
        target.Name = source.Name;
        target.Description = source.Description;
        target.Color = source.Color ?? target.Color;
        target.TimeZoneId = source.TimeZoneId ?? target.TimeZoneId;
        target.OwnerId = source.OwnerId ?? target.OwnerId;
        target.Visibility = source.Visibility;
        target.Shares = source.Shares ?? [];
        target.ConflictPolicy = source.ConflictPolicy;
        target.Capacity = source.Capacity < 1 ? target.Capacity : source.Capacity;
        target.ParentCalendarId = source.ParentCalendarId;
        target.Enabled = source.Enabled;
        target.Source = source.Source;
        target.SourceId = source.SourceId;

        foreach (var property in source.Properties)
        {
            target.Properties[property.Key] = property.Value;
        }
    }
}
