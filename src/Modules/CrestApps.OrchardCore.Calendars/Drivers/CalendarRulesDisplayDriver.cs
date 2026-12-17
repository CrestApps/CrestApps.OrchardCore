using CrestApps.OrchardCore.Calendars.Models;
using CrestApps.OrchardCore.Calendars.Services;
using CrestApps.OrchardCore.Calendars.ViewModels;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Calendars.Drivers;

/// <summary>
/// The Overlaps card of the calendar editor: whether events may overlap, how many at once, and for a room or a piece of
/// equipment, the one it is a part of.
/// </summary>
internal sealed class CalendarRulesDisplayDriver : DisplayDriver<Calendar>
{
    private static readonly LocalizationSource _overlapsSource = LocalizationSource.Create<CalendarRulesDisplayDriver>("Overlaps");

    private const int MaxParentOptions = 500;

    private readonly ICalendarService _calendarService;

    internal readonly IStringLocalizer S;

    public CalendarRulesDisplayDriver(
        ICalendarService calendarService,
        IStringLocalizer<CalendarRulesDisplayDriver> stringLocalizer)
    {
        _calendarService = calendarService;
        S = stringLocalizer;
    }

    public override async Task<IDisplayResult> EditAsync(Calendar calendar, BuildEditorContext context)
    {
        var isResource = calendar.OwnerKind == CalendarOwnerKind.Resource;
        var parentOptions = new List<SelectListItem>();
        var parts = new List<string>();

        if (isResource)
        {
            var descendants = await _calendarService.GetDescendantsAsync(calendar);
            var excluded = descendants.Select(descendant => descendant.ItemId).Append(calendar.ItemId).ToHashSet(StringComparer.Ordinal);
            var calendars = await _calendarService.ListAsync(new CalendarListQuery { Limit = MaxParentOptions });

            parentOptions.AddRange(calendars
                .Where(other => other.OwnerKind == CalendarOwnerKind.Resource && !excluded.Contains(other.ItemId))
                .Select(other => new SelectListItem(other.Name, other.ItemId, other.ItemId == calendar.ParentCalendarId)));

            parts.AddRange(descendants.Select(descendant => descendant.Name).Order(StringComparer.CurrentCultureIgnoreCase));
        }

        return Initialize<CalendarRulesViewModel>("CalendarRules_Edit", model =>
        {
            model.LimitOverlaps = calendar.ConflictPolicy == CalendarConflictPolicy.LimitConcurrent;
            model.Capacity = Math.Max(1, calendar.Capacity);
            model.IsResource = isResource;
            model.ParentCalendarId = calendar.ParentCalendarId;
            model.ParentOptions = parentOptions;
            model.Parts = parts;
        }).Location(l => l.Zone("Content", "15").Card(_overlapsSource, "4"));
    }

    public override async Task<IDisplayResult> UpdateAsync(Calendar calendar, UpdateEditorContext context)
    {
        var model = new CalendarRulesViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        if (model.Capacity < 1)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.Capacity), S["The number of events that may overlap must be at least 1."]);
        }

        calendar.ConflictPolicy = model.LimitOverlaps ? CalendarConflictPolicy.LimitConcurrent : CalendarConflictPolicy.AllowOverlaps;
        calendar.Capacity = Math.Max(1, model.Capacity);

        if (calendar.OwnerKind == CalendarOwnerKind.Resource)
        {
            calendar.ParentCalendarId = string.IsNullOrWhiteSpace(model.ParentCalendarId) ? null : model.ParentCalendarId;
        }

        return await EditAsync(calendar, context);
    }
}
