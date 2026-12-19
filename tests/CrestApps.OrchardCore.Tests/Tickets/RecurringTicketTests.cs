using CrestApps.Core.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Tickets.Core.Services;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.Extensions.DependencyInjection;
using NodaTime;

namespace CrestApps.OrchardCore.Tests.Tickets;

/// <summary>
/// Recurring tickets (WP04-T02): occurrences at the schedule's wall-clock time across daylight-saving changes, one ticket
/// per occurrence however often the schedule runs, and occurrences skipped while the previous ticket is open.
/// </summary>
public sealed class RecurringTicketTests
{
    private const string TemplateId = "4tkrecurtemplate0000000000";

    [Fact]
    public void Dst_OccurrenceAtLocalTime()
    {
        // Arrange: every Monday at 09:00 in New York, over the end of daylight saving time (1 November 2026).
        var schedule = new RecurringTicketSchedule
        {
            RecurrenceRule = "FREQ=WEEKLY;BYDAY=MO",
            StartsOn = new DateOnly(2026, 10, 26),
            TimeOfDay = new TimeOnly(9, 0),
            TimeZoneId = "America/New_York",
        };

        // Act
        var occurrences = RecurringTicketCalendar.Occurrences(schedule).Take(2).ToList();
        var runs = occurrences.Select(occurrence => RecurringTicketCalendar.RunUtc(schedule, occurrence)).ToList();

        // Assert: 09:00 each Monday, 13:00 UTC under daylight time and 14:00 UTC after it.
        Assert.Equal([new LocalDateTime(2026, 10, 26, 9, 0), new LocalDateTime(2026, 11, 2, 9, 0)], occurrences);
        Assert.Equal([new DateTime(2026, 10, 26, 13, 0, 0, DateTimeKind.Utc), new DateTime(2026, 11, 2, 14, 0, 0, DateTimeKind.Utc)], runs);
    }

    [Fact]
    public void LeadDays_OpenTheTicketBeforeTheOccurrence_AndTheEndRuleStopsIt()
    {
        // Arrange: on the first of each month, three days ahead, three times.
        var schedule = new RecurringTicketSchedule
        {
            RecurrenceRule = "FREQ=MONTHLY;BYMONTHDAY=1",
            StartsOn = new DateOnly(2026, 12, 1),
            TimeOfDay = new TimeOnly(8, 30),
            TimeZoneId = "America/New_York",
            LeadDays = 3,
            EndRule = RecurringTicketEndRule.AfterOccurrences,
            EndAfterOccurrences = 3,
        };

        // Act
        RecurringTicketCalendar.Plan(schedule);
        var all = RecurringTicketCalendar.Occurrences(schedule).ToList();

        // Assert
        Assert.Equal(new DateTime(2026, 12, 1, 8, 30, 0), schedule.NextOccurrence);
        Assert.Equal(new DateTime(2026, 11, 28, 13, 30, 0, DateTimeKind.Utc), schedule.NextRunUtc);
        Assert.Equal(3, all.Count);
        Assert.Equal(new LocalDateTime(2027, 2, 1, 8, 30), all[^1]);
    }

    [Fact]
    public async Task SkipWhenPreviousOpen()
    {
        // Arrange: daily at 09:00 UTC from 31 October; on 2 November at noon three occurrences are due.
        var schedules = new InMemoryCatalog<RecurringTicketSchedule>();
        await using var kit = await CreateKitAsync(schedules);
        var schedule = Schedule(RecurringTicketWhenPreviousOpen.Skip);
        await schedules.CreateAsync(schedule, TestContext.Current.CancellationToken);

        // Act
        var occurrences = await kit.RunAsync(services => services.GetRequiredService<IRecurringTicketService>().RunAsync(schedule.ItemId, TestContext.Current.CancellationToken));

        // Assert: the first opened a ticket; the next two found it open and were skipped.
        Assert.Equal(3, occurrences.Count);
        Assert.NotNull(occurrences[0].TicketId);
        Assert.False(occurrences[0].Skipped);
        Assert.All(occurrences.Skip(1), occurrence => Assert.True(occurrence.Skipped));
        Assert.Equal(occurrences[0].TicketId, schedule.LastTicketId);
        Assert.Equal(new DateTime(2026, 11, 3, 9, 0, 0), schedule.NextOccurrence);
        Assert.Equal(1, kit.Observers.Events.Count(name => name == "Created"));
    }

    [Fact]
    public async Task Occurrence_OncePerDate_WhenRunAgain()
    {
        // Arrange
        var schedules = new InMemoryCatalog<RecurringTicketSchedule>();
        await using var kit = await CreateKitAsync(schedules);
        var schedule = Schedule(RecurringTicketWhenPreviousOpen.Create);
        await schedules.CreateAsync(schedule, TestContext.Current.CancellationToken);

        // Act
        var first = await kit.RunAsync(services => services.GetRequiredService<IRecurringTicketService>().RunAsync(schedule.ItemId, TestContext.Current.CancellationToken));
        var second = await kit.RunAsync(services => services.GetRequiredService<IRecurringTicketService>().RunAsync(schedule.ItemId, TestContext.Current.CancellationToken));

        // Assert: one ticket per occurrence date, each with the date in its subject; nothing the second time.
        Assert.Equal(3, first.Count(occurrence => occurrence.TicketId is not null));
        Assert.Empty(second);
        Assert.Equal(3, kit.Observers.Events.Count(name => name == "Created"));
        Assert.Equal(3, first.Select(occurrence => occurrence.Occurrence.Date).Distinct().Count());
        Assert.Equal(3, schedule.OccurrenceCount);
    }

    [Fact]
    public void TurnedOnAgain_MissedOccurrencesAreNotOpened()
    {
        // Arrange: a daily schedule that was off since 31 October; it is turned on at noon on 2 November.
        var schedule = Schedule(RecurringTicketWhenPreviousOpen.Create);

        // Act
        RecurringTicketCalendar.SkipPast(schedule, new DateTime(2026, 11, 2, 12, 0, 0, DateTimeKind.Utc));

        // Assert: the next occurrence is the first still to come.
        Assert.Equal(new DateTime(2026, 11, 3, 9, 0, 0), schedule.NextOccurrence);
        Assert.Equal(new DateTime(2026, 11, 2, 9, 0, 0), schedule.LastOccurrence);
        Assert.Equal(0, schedule.OccurrenceCount);
    }

    private static RecurringTicketSchedule Schedule(RecurringTicketWhenPreviousOpen whenPreviousOpen)
    {
        var schedule = new RecurringTicketSchedule
        {
            ItemId = "4tkrecurschedule0000000000",
            Name = "Daily check",
            TemplateId = TemplateId,
            RecurrenceRule = "FREQ=DAILY",
            StartsOn = new DateOnly(2026, 10, 31),
            TimeOfDay = new TimeOnly(9, 0),
            TimeZoneId = "UTC",
            DeskId = "support",
            WhenPreviousOpen = whenPreviousOpen,
        };

        RecurringTicketCalendar.Plan(schedule);

        return schedule;
    }

    private static Task<TicketKit> CreateKitAsync(InMemoryCatalog<RecurringTicketSchedule> schedules)
    {
        var templates = new InMemoryCatalog<TicketTemplate>();
        templates.Entries.Add(new TicketTemplate
        {
            ItemId = TemplateId,
            Name = "Daily check",
            TicketType = TicketsConstants.DefaultContentType,
            Subject = "Check the backups",
        });

        return TicketKit.CreateAsync(configureServices: services =>
        {
            services.AddSingleton<ICatalog<TicketTemplate>>(templates);
            services.AddSingleton<ICatalog<RecurringTicketSchedule>>(schedules);
            services.AddScoped<ITicketTemplateService, DefaultTicketTemplateService>();
            services.AddScoped<IRecurringTicketService, DefaultRecurringTicketService>();
        });
    }
}
