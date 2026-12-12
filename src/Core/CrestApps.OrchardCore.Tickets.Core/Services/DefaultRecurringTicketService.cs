using System.Globalization;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Tickets.Core.Indexes;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.ContentManagement;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.Tickets.Core.Services;

/// <summary>
/// Runs recurring ticket schedules. A schedule is run under a lock named after it, read again inside the lock, and each
/// occurrence is recorded on the schedule (its last occurrence moves past it) in the same unit of work as its ticket:
/// the ticket service commits both together, so an occurrence that opened a ticket is never handled again, after a
/// restart or on another node (the key is the schedule and the occurrence's date).
/// </summary>
public sealed class DefaultRecurringTicketService : IRecurringTicketService
{
    /// <summary>
    /// The channel of the tickets recurring schedules open.
    /// </summary>
    public const string Channel = "Recurring";

    // A schedule late by more occurrences than this (a long outage) catches up over several runs.
    private const int MaxOccurrencesPerRun = 50;

    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromMinutes(10);

    private readonly ICatalog<RecurringTicketSchedule> _schedules;
    private readonly ITicketTemplateService _templates;
    private readonly ITicketService _tickets;
    private readonly IDistributedLock _distributedLock;
    private readonly ISession _session;
    private readonly IClock _clock;
    private readonly IEnumerable<IRecurringTicketObserver> _observers;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="DefaultRecurringTicketService"/> class.
    /// </summary>
    public DefaultRecurringTicketService(
        ICatalog<RecurringTicketSchedule> schedules,
        ITicketTemplateService templates,
        ITicketService tickets,
        IDistributedLock distributedLock,
        ISession session,
        IClock clock,
        IEnumerable<IRecurringTicketObserver> observers,
        ILogger<DefaultRecurringTicketService> logger,
        IStringLocalizer<DefaultRecurringTicketService> stringLocalizer)
    {
        _schedules = schedules;
        _templates = templates;
        _tickets = tickets;
        _distributedLock = distributedLock;
        _session = session;
        _clock = clock;
        _observers = observers;
        _logger = logger;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<RecurringTicketOccurrence>> RunDueAsync(int maxSchedules = 100, CancellationToken cancellationToken = default)
    {
        var now = _clock.UtcNow;
        var due = await _session.QueryIndex<RecurringTicketScheduleIndex>(index => index.Enabled && index.NextRunUtc != null && index.NextRunUtc <= now, collection: TicketsConstants.CollectionName)
            .OrderBy(index => index.NextRunUtc)
            .Take(Math.Max(1, maxSchedules))
            .ListAsync(cancellationToken);
        var occurrences = new List<RecurringTicketOccurrence>();

        foreach (var row in due)
        {
            try
            {
                occurrences.AddRange(await RunAsync(row.ItemId, cancellationToken));
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // One schedule that fails never holds up the others; it is tried again on the next run.
                _logger.LogError(exception, "A recurring ticket schedule failed to run.");
            }
        }

        return occurrences;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<RecurringTicketOccurrence>> RunAsync(string scheduleId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(scheduleId))
        {
            return [];
        }

        var (locker, locked) = await _distributedLock.TryAcquireLockAsync($"recurring-ticket:{scheduleId}", _lockTimeout, _lockExpiration);

        if (!locked)
        {
            return [];
        }

        await using var acquired = locker;

        // Read again inside the lock: another run may have handled the occurrences meanwhile.
        var schedule = await _schedules.FindByIdAsync(scheduleId, cancellationToken);

        if (schedule is null || !schedule.Enabled)
        {
            return [];
        }

        var done = new List<RecurringTicketOccurrence>();
        var now = _clock.UtcNow;

        for (var handled = 0; handled < MaxOccurrencesPerRun; handled++)
        {
            if (RecurringTicketCalendar.ToLocal(schedule.NextOccurrence) is not { } occurrence || schedule.NextRunUtc is not { } runUtc || runUtc > now)
            {
                break;
            }

            // An occurrence at or before the last one handled was done already: only the plan moves on.
            if (RecurringTicketCalendar.ToLocal(schedule.LastOccurrence) is { } last && occurrence <= last)
            {
                RecurringTicketCalendar.PlanAfter(schedule, occurrence);
                await _schedules.UpdateAsync(schedule, cancellationToken);

                continue;
            }

            var skip = schedule.WhenPreviousOpen == RecurringTicketWhenPreviousOpen.Skip && await IsOpenAsync(schedule.LastTicketId);

            schedule.LastOccurrence = RecurringTicketCalendar.ToStored(occurrence);
            schedule.OccurrenceCount++;
            RecurringTicketCalendar.PlanAfter(schedule, occurrence);

            if (skip)
            {
                await _schedules.UpdateAsync(schedule, cancellationToken);
                done.Add(new RecurringTicketOccurrence(schedule.ItemId, schedule.LastOccurrence.Value, null, Skipped: true, []));

                continue;
            }

            var template = await _templates.FindAsync(schedule.TemplateId, cancellationToken);

            if (template is null)
            {
                await _schedules.UpdateAsync(schedule, cancellationToken);
                done.Add(new RecurringTicketOccurrence(schedule.ItemId, schedule.LastOccurrence.Value, null, Skipped: false, [S["The schedule's ticket template doesn't exist."].Value]));
                _logger.LogWarning("A recurring ticket schedule names a ticket template that doesn't exist, so an occurrence opened no ticket.");

                continue;
            }

            // Staged before the ticket: the ticket service commits the schedule's move with the new ticket.
            await _schedules.UpdateAsync(schedule, cancellationToken);

            var result = await _templates.ApplyAsync(template, new TicketCreateRequest
            {
                Subject = Subject(template, occurrence),
                AccountId = schedule.AccountId,
                DeskId = schedule.DeskId,
                TeamId = schedule.TeamId,
                AssigneeId = schedule.AssigneeId,
                Channel = Channel,
            }, new TicketActor { Name = S["Recurring ticket: {0}", schedule.Name] }, cancellationToken);

            // Creating the ticket committed the session, which forgets the schedule read before it: saving that copy again
            // would insert a second row of the schedule. Read the committed schedule again before changing it.
            schedule = await _schedules.FindByIdAsync(scheduleId, cancellationToken) ?? schedule;

            if (result.Succeeded)
            {
                schedule.LastTicketId = result.Ticket.ContentItemId;
                await _schedules.UpdateAsync(schedule, cancellationToken);
            }
            else
            {
                _logger.LogWarning("A recurring ticket schedule's occurrence opened no ticket: {Errors}", string.Join(" ", result.Errors));
            }

            done.Add(new RecurringTicketOccurrence(schedule.ItemId, schedule.LastOccurrence.Value, result.Ticket?.ContentItemId, Skipped: false, result.Errors));
        }

        foreach (var occurrence in done)
        {
            foreach (var observer in _observers)
            {
                try
                {
                    await (occurrence.Skipped
                        ? observer.SkippedAsync(schedule, occurrence, cancellationToken)
                        : occurrence.TicketId is null ? Task.CompletedTask : observer.CreatedAsync(schedule, occurrence, cancellationToken));
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    _logger.LogError(exception, "A recurring ticket observer failed.");
                }
            }
        }

        return done;
    }

    /// <inheritdoc/>
    public void Plan(RecurringTicketSchedule schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);

        RecurringTicketCalendar.Plan(schedule);
    }

    /// <inheritdoc/>
    public IReadOnlyList<DateTime> Preview(RecurringTicketSchedule schedule, int count)
    {
        ArgumentNullException.ThrowIfNull(schedule);

        var after = RecurringTicketCalendar.ToLocal(schedule.LastOccurrence);

        return [.. RecurringTicketCalendar.Occurrences(schedule)
            .Where(occurrence => after is null || occurrence > after.Value)
            .Take(Math.Max(0, count))
            .Select(occurrence => RecurringTicketCalendar.ToStored(occurrence).Value)];
    }

    private async Task<bool> IsOpenAsync(string ticketId)
        => !string.IsNullOrEmpty(ticketId)
            && await _tickets.GetAsync(ticketId) is { } ticket
            && ticket.TryGet<TicketPart>(out var part)
            && part.StatusCategory is not (TicketStatusCategory.Solved or TicketStatusCategory.Closed)
            && string.IsNullOrEmpty(part.MergedIntoId);

    private static string Subject(TicketTemplate template, NodaTime.LocalDateTime occurrence)
    {
        var subject = string.IsNullOrWhiteSpace(template.Subject) ? template.Name : template.Subject.Trim();

        return $"{subject} ({occurrence.Date.ToDateOnly().ToString("d", CultureInfo.CurrentCulture)})";
    }
}
