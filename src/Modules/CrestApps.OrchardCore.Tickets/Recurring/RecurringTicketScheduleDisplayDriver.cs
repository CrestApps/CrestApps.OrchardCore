using System.Globalization;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Tickets.Core.Services;
using CrestApps.OrchardCore.Tickets.Drivers;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tickets.Recurring;

/// <summary>
/// The row and the editor of a recurring ticket schedule: its General, Schedule, Tickets and Rules cards, and the next
/// occurrences it will open.
/// </summary>
[Feature(TicketsConstants.Features.Recurring)]
internal sealed class RecurringTicketScheduleDisplayDriver : TicketSettingsDisplayDriverBase<RecurringTicketSchedule>
{
    private static readonly LocalizationSource _generalSource = LocalizationSource.Create<RecurringTicketScheduleDisplayDriver>("General");
    private static readonly LocalizationSource _scheduleSource = LocalizationSource.Create<RecurringTicketScheduleDisplayDriver>("Schedule");
    private static readonly LocalizationSource _ticketsSource = LocalizationSource.Create<RecurringTicketScheduleDisplayDriver>("Tickets");
    private static readonly LocalizationSource _rulesSource = LocalizationSource.Create<RecurringTicketScheduleDisplayDriver>("Rules");

    private const int PreviewCount = 5;

    private readonly ITicketTemplateService _templates;
    private readonly ICatalog<TicketDesk> _desks;
    private readonly IRecurringTicketService _recurring;
    private readonly ITimeZoneSelectListProvider _timeZones;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    public RecurringTicketScheduleDisplayDriver(
        ITicketTemplateService templates,
        ICatalog<TicketDesk> desks,
        IRecurringTicketService recurring,
        ITimeZoneSelectListProvider timeZones,
        IClock clock,
        IStringLocalizer<RecurringTicketScheduleDisplayDriver> stringLocalizer)
    {
        _templates = templates;
        _desks = desks;
        _recurring = recurring;
        _timeZones = timeZones;
        _clock = clock;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    protected override string Column => "Next";

    /// <inheritdoc/>
    public override IDisplayResult Edit(RecurringTicketSchedule schedule, BuildEditorContext context)
        => Combine(
            Initialize<RecurringTicketScheduleViewModel>("RecurringTicketScheduleFields_Edit", model => PopulateAsync(schedule, model))
                .Location(l => l.Zone("Content", "1").Card(_generalSource, "10")),
            Initialize<RecurringTicketScheduleViewModel>("RecurringTicketScheduleRepeat_Edit", model => PopulateAsync(schedule, model))
                .Location(l => l.Zone("Content", "2").Card(_scheduleSource, "20")),
            Initialize<RecurringTicketScheduleViewModel>("RecurringTicketScheduleTickets_Edit", model => PopulateAsync(schedule, model))
                .Location(l => l.Zone("Content", "3").Card(_ticketsSource, "30")),
            Initialize<RecurringTicketScheduleViewModel>("RecurringTicketScheduleRules_Edit", model => PopulateAsync(schedule, model))
                .Location(l => l.Zone("Content", "4").Card(_rulesSource, "40")));

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(RecurringTicketSchedule schedule, UpdateEditorContext context)
    {
        var model = new RecurringTicketScheduleViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var turnedOn = !schedule.Enabled && model.Enabled && !context.IsNew;

        schedule.Name = model.Name?.Trim();
        schedule.TemplateId = Clean(model.TemplateId);
        schedule.Enabled = model.Enabled;
        schedule.RecurrenceRule = Clean(model.RecurrenceRule)?.ToUpperInvariant();
        schedule.StartsOn = model.StartsOn ?? default;
        schedule.TimeOfDay = model.TimeOfDay ?? new TimeOnly(9, 0);
        schedule.TimeZoneId = Clean(model.TimeZoneId);
        schedule.AccountId = PartyId(model.Account);
        schedule.DeskId = Clean(model.DeskId);
        schedule.TeamId = Clean(model.TeamId);
        schedule.AssigneeId = PartyId(model.Assignee);
        schedule.LeadDays = model.LeadDays;
        schedule.EndRule = model.EndRule;
        schedule.EndsOn = model.EndRule == RecurringTicketEndRule.OnDate ? model.EndsOn : null;
        schedule.EndAfterOccurrences = model.EndRule == RecurringTicketEndRule.AfterOccurrences ? model.EndAfterOccurrences : null;
        schedule.WhenPreviousOpen = model.WhenPreviousOpen;

        // Occurrences missed while the schedule was off aren't opened late.
        if (turnedOn)
        {
            RecurringTicketCalendar.SkipPast(schedule, _clock.UtcNow);
        }

        return Edit(schedule, context);
    }

    private async ValueTask PopulateAsync(RecurringTicketSchedule schedule, RecurringTicketScheduleViewModel model)
    {
        model.Name = schedule.Name;
        model.TemplateId = schedule.TemplateId;
        model.Enabled = schedule.Enabled;
        model.RecurrenceRule = schedule.RecurrenceRule;
        model.StartsOn = schedule.StartsOn == default ? null : schedule.StartsOn;
        model.TimeOfDay = schedule.TimeOfDay;
        model.TimeZoneId = schedule.TimeZoneId;
        model.Account = string.IsNullOrEmpty(schedule.AccountId) ? null : new PartyRef(PartyKinds.Account, schedule.AccountId).ToString();
        model.DeskId = schedule.DeskId;
        model.TeamId = schedule.TeamId;
        model.Assignee = string.IsNullOrEmpty(schedule.AssigneeId) ? null : new PartyRef(PartyKinds.User, schedule.AssigneeId).ToString();
        model.LeadDays = schedule.LeadDays;
        model.EndRule = schedule.EndRule;
        model.EndsOn = schedule.EndsOn;
        model.EndAfterOccurrences = schedule.EndAfterOccurrences;
        model.WhenPreviousOpen = schedule.WhenPreviousOpen;
        model.OccurrenceCount = schedule.OccurrenceCount;
        model.LastOccurrence = schedule.LastOccurrence;
        model.Templates = [.. (await _templates.ListAsync()).Select(template => new SelectListItem(template.Name, template.ItemId, template.ItemId == schedule.TemplateId))];
        model.Desks = [.. (await _desks.GetAllAsync()).OrderBy(desk => desk.Name, StringComparer.CurrentCultureIgnoreCase).Select(desk => new SelectListItem(desk.Name, desk.ItemId, desk.ItemId == schedule.DeskId))];
        model.TimeZones = [.. await _timeZones.GetTimeZoneOptionsAsync(schedule.TimeZoneId)];

        // The occurrences still to come, as wall-clock times of the schedule's own time zone.
        model.Preview = string.IsNullOrWhiteSpace(schedule.RecurrenceRule) || schedule.StartsOn == default
            ? []
            : [.. _recurring.Preview(schedule, PreviewCount).Select(occurrence => occurrence.ToString("g", CultureInfo.CurrentCulture))];
    }

    private static string PartyId(string value)
        => PartyRef.TryParse(value, out var party) && !party.IsEmpty ? party.Id : null;

    private static string Clean(string value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

/// <summary>
/// The editor of a recurring ticket schedule.
/// </summary>
public class RecurringTicketScheduleViewModel
{
    public string Name { get; set; }

    public string TemplateId { get; set; }

    public bool Enabled { get; set; }

    public string RecurrenceRule { get; set; }

    public DateOnly? StartsOn { get; set; }

    public TimeOnly? TimeOfDay { get; set; }

    public string TimeZoneId { get; set; }

    public string Account { get; set; }

    public string DeskId { get; set; }

    public string TeamId { get; set; }

    public string Assignee { get; set; }

    public int LeadDays { get; set; }

    public RecurringTicketEndRule EndRule { get; set; }

    public DateOnly? EndsOn { get; set; }

    public int? EndAfterOccurrences { get; set; }

    public RecurringTicketWhenPreviousOpen WhenPreviousOpen { get; set; }

    [BindNever]
    public int OccurrenceCount { get; set; }

    [BindNever]
    public DateTime? LastOccurrence { get; set; }

    [BindNever]
    public List<string> Preview { get; set; } = [];

    [BindNever]
    public List<SelectListItem> Templates { get; set; } = [];

    [BindNever]
    public List<SelectListItem> Desks { get; set; } = [];

    [BindNever]
    public List<SelectListItem> TimeZones { get; set; } = [];
}
