using System.ComponentModel.DataAnnotations;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Calendars.Recurrence;
using CrestApps.OrchardCore.Tickets.Core.Services;
using CrestApps.OrchardCore.Tickets.Models;
using Microsoft.Extensions.Localization;
using NodaTime;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tickets.Core.Handlers;

/// <summary>
/// Checks a recurring ticket schedule, from the editor and a recipe alike, and plans its next occurrence from its rule
/// whenever it is saved, so a changed rule, start, time zone or lead days take effect at once. An occurrence already
/// handled is never planned again.
/// </summary>
public sealed class RecurringTicketScheduleHandler : CatalogEntryHandlerBase<RecurringTicketSchedule>
{
    /// <summary>
    /// The most lead days a schedule has.
    /// </summary>
    public const int MaxLeadDays = 365;

    private readonly ICatalog<TicketTemplate> _templates;
    private readonly ILocalClock _localClock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="RecurringTicketScheduleHandler"/> class.
    /// </summary>
    /// <param name="templates">The ticket templates.</param>
    /// <param name="localClock">The local clock, for the site's time zone.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public RecurringTicketScheduleHandler(ICatalog<TicketTemplate> templates, ILocalClock localClock, IStringLocalizer<RecurringTicketScheduleHandler> stringLocalizer)
    {
        _templates = templates;
        _localClock = localClock;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override async Task CreatingAsync(CreatingContext<RecurringTicketSchedule> context, CancellationToken cancellationToken = default)
    {
        await DefaultTimeZoneAsync(context.Model);
        RecurringTicketCalendar.Plan(context.Model);
    }

    /// <inheritdoc/>
    public override async Task UpdatingAsync(UpdatingContext<RecurringTicketSchedule> context, CancellationToken cancellationToken = default)
    {
        await DefaultTimeZoneAsync(context.Model);
        RecurringTicketCalendar.Plan(context.Model);
    }

    /// <inheritdoc/>
    public override async Task ValidatingAsync(ValidatingContext<RecurringTicketSchedule> context, CancellationToken cancellationToken = default)
    {
        var schedule = context.Model;

        if (string.IsNullOrWhiteSpace(schedule.TemplateId) || await _templates.FindByIdAsync(schedule.TemplateId.Trim(), cancellationToken) is null)
        {
            context.Result.Fail(new ValidationResult(S["Choose the ticket template each occurrence opens."], [nameof(RecurringTicketSchedule.TemplateId)]));
        }

        if (string.IsNullOrWhiteSpace(schedule.RecurrenceRule) || !RecurrenceRule.TryParse(schedule.RecurrenceRule.Trim(), out _, out _))
        {
            context.Result.Fail(new ValidationResult(S["Write a valid repeat rule, such as FREQ=MONTHLY;BYMONTHDAY=1."], [nameof(RecurringTicketSchedule.RecurrenceRule)]));
        }

        if (!string.IsNullOrWhiteSpace(schedule.TimeZoneId) && DateTimeZoneProviders.Tzdb.GetZoneOrNull(schedule.TimeZoneId.Trim()) is null)
        {
            context.Result.Fail(new ValidationResult(S["Choose a time zone."], [nameof(RecurringTicketSchedule.TimeZoneId)]));
        }

        if (schedule.StartsOn == default)
        {
            context.Result.Fail(new ValidationResult(S["Choose the day of the first occurrence."], [nameof(RecurringTicketSchedule.StartsOn)]));
        }

        if (schedule.LeadDays is < 0 or > MaxLeadDays)
        {
            context.Result.Fail(new ValidationResult(S["Lead days are between 0 and {0}.", MaxLeadDays], [nameof(RecurringTicketSchedule.LeadDays)]));
        }

        if (schedule.EndRule == RecurringTicketEndRule.OnDate && (schedule.EndsOn is null || schedule.EndsOn < schedule.StartsOn))
        {
            context.Result.Fail(new ValidationResult(S["Choose a last day on or after the first."], [nameof(RecurringTicketSchedule.EndsOn)]));
        }

        if (schedule.EndRule == RecurringTicketEndRule.AfterOccurrences && schedule.EndAfterOccurrences is not > 0)
        {
            context.Result.Fail(new ValidationResult(S["Give how many occurrences the schedule has."], [nameof(RecurringTicketSchedule.EndAfterOccurrences)]));
        }

        if (!Enum.IsDefined(schedule.EndRule) || !Enum.IsDefined(schedule.WhenPreviousOpen))
        {
            context.Result.Fail(new ValidationResult(S["Choose when the schedule ends and what it does while the previous ticket is open."], [nameof(RecurringTicketSchedule.EndRule)]));
        }
    }

    // A schedule without a time zone keeps the site's, so its occurrences don't move when the site's changes.
    private async Task DefaultTimeZoneAsync(RecurringTicketSchedule schedule)
    {
        if (string.IsNullOrWhiteSpace(schedule.TimeZoneId))
        {
            schedule.TimeZoneId = (await _localClock.GetLocalTimeZoneAsync())?.TimeZoneId;
        }
    }
}
