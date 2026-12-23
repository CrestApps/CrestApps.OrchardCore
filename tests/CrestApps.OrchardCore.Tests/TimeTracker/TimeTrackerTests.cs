using System.Globalization;
using CrestApps.OrchardCore.Reports;
using CrestApps.OrchardCore.Reports.Models;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.TimeTracker;
using CrestApps.OrchardCore.TimeTracker.Core.Indexes;
using CrestApps.OrchardCore.TimeTracker.Core.Services;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Reports;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.TimeTracker;

public sealed class TimeTrackerTests
{
    // Monday 2 November 2026, 9:00 in New York.
    private static readonly DateTime _nine = new(2026, 11, 2, 14, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task SwitchingStage_EndsTheOneBefore_AndTheDayAddsUpByCategory()
    {
        // Arrange (Payable counts Work and Lunch is unpaid; Billable counts only client work; Overtime counts half again)
        await using var kit = await Kit.CreateAsync();
        var payable = await kit.CategoryAsync("Payable");
        var billable = await kit.CategoryAsync("Billable");
        var breaks = await kit.CategoryAsync("Break");
        var work = await kit.StageAsync("Work", payable, billable);
        var admin = await kit.StageAsync("Admin", payable);
        var lunch = await kit.StageAsync("Lunch", breaks);

        // Act (9:00 work, 11:00 admin, 12:00 lunch, 12:30 work, 17:00 out)
        await kit.SwitchAsync(work, 0);
        await kit.SwitchAsync(admin, 120);
        await kit.SwitchAsync(lunch, 180);
        await kit.SwitchAsync(work, 210);

        kit.Now = _nine.AddMinutes(480);

        var outResult = await kit.Harness.RunAsync(services => services.GetRequiredService<ITimeTrackerService>().ClockOutAsync("ana", "ana"));
        var again = await kit.Harness.RunAsync(services => services.GetRequiredService<ITimeTrackerService>().ClockOutAsync("ana", "ana"));
        var entries = await kit.Harness.RunAsync(services => services.GetRequiredService<ITimeTrackerService>().ListAsync(new TimeEntryQuery { UserIds = ["ana"] }), commit: false);
        var totals = Assert.Single(await kit.TotalsAsync(false));

        // Assert
        Assert.True(outResult.Succeeded);
        Assert.Equal("Not clocked in.", Assert.Single(again.Errors));
        Assert.Equal(4, entries.Count);
        Assert.All(entries, entry => Assert.NotNull(entry.EndUtc));
        Assert.Equal(entries.Select(entry => entry.EndUtc.Value).Take(3), entries.Skip(1).Select(entry => entry.StartUtc));
        Assert.Equal(480, totals.TotalMinutes);
        Assert.Equal(450m, totals.MinutesByCategory[payable.ItemId]);
        Assert.Equal(390m, totals.MinutesByCategory[billable.ItemId]);
        Assert.Equal(30m, totals.MinutesByCategory[breaks.ItemId]);
        Assert.Equal(390, totals.MinutesByStage[work.ItemId]);
    }

    [Fact]
    public async Task ACategoryFactor_CountsItsMinutesAgain_AndOpenTimeCountsUpToNow()
    {
        await using var kit = await Kit.CreateAsync();
        var premium = await kit.CategoryAsync("Overtime premium", 1.5m);
        var overtime = await kit.StageAsync("Overtime", premium);

        await kit.SwitchAsync(overtime, 0);

        kit.Now = _nine.AddMinutes(60);

        var totals = Assert.Single(await kit.TotalsAsync(false));

        Assert.Equal(60, totals.TotalMinutes);
        Assert.Equal(90m, totals.MinutesByCategory[premium.ItemId]);
    }

    [Fact]
    public async Task TotalsByDay_SplitAnEntryAtLocalMidnight()
    {
        await using var kit = await Kit.CreateAsync();
        var payable = await kit.CategoryAsync("Payable");
        var night = await kit.StageAsync("Night work", payable);

        // 22:00 to 02:00 in New York.
        var start = new DateTime(2026, 11, 3, 3, 0, 0, DateTimeKind.Utc);

        kit.Now = start.AddHours(10);

        var added = await kit.Harness.RunAsync(services => services.GetRequiredService<ITimeTrackerService>().AddAsync(
            new TimeEntry { UserId = "ana", UserName = "ana", StageId = night.ItemId, StartUtc = start, EndUtc = start.AddHours(4) }, "manager", "Forgot to clock in."));
        var days = await kit.TotalsAsync(true, start.AddDays(-1), start.AddDays(1));

        Assert.True(added.Succeeded, string.Join(" ", added.Errors));
        Assert.Equal([new DateOnly(2026, 11, 2), new DateOnly(2026, 11, 3)], days.Select(row => row.Date.Value));
        Assert.Equal([120, 120], days.Select(row => row.TotalMinutes));
    }

    [Fact]
    public async Task AManagerEdit_NeedsAReason_KeepsWhatItWas_TellsObservers_AndOverlapsAreRefused()
    {
        await using var kit = await Kit.CreateAsync();
        var payable = await kit.CategoryAsync("Payable");
        var work = await kit.StageAsync("Work", payable);
        var lunch = await kit.StageAsync("Lunch");

        await kit.SwitchAsync(work, 0);
        await kit.SwitchAsync(lunch, 180);
        await kit.SwitchAsync(work, 240);

        kit.Now = _nine.AddMinutes(300);

        var entries = await kit.Harness.RunAsync(services => services.GetRequiredService<ITimeTrackerService>().ListAsync(new TimeEntryQuery { UserIds = ["ana"] }), commit: false);
        var lunchEntry = entries[1];

        var noReason = await kit.Harness.RunAsync(services => services.GetRequiredService<ITimeTrackerService>().UpdateAsync(lunchEntry.ItemId, lunch.ItemId, _nine.AddMinutes(180), _nine.AddMinutes(210), null, "manager", null));
        var overlap = await kit.Harness.RunAsync(services => services.GetRequiredService<ITimeTrackerService>().UpdateAsync(lunchEntry.ItemId, lunch.ItemId, _nine.AddMinutes(170), _nine.AddMinutes(210), null, "manager", "Lunch was shorter."));
        var shorter = await kit.Harness.RunAsync(services => services.GetRequiredService<ITimeTrackerService>().UpdateAsync(lunchEntry.ItemId, lunch.ItemId, _nine.AddMinutes(180), _nine.AddMinutes(210), "Back early", "manager", "Lunch was shorter."));
        var removed = await kit.Harness.RunAsync(services => services.GetRequiredService<ITimeTrackerService>().DeleteAsync(lunchEntry.ItemId, "manager", null));

        Assert.Equal("Say why the time is changed.", Assert.Single(noReason.Errors));
        Assert.StartsWith("It overlaps other time from", Assert.Single(overlap.Errors));
        Assert.True(shorter.Succeeded, string.Join(" ", shorter.Errors));

        var change = Assert.Single(shorter.Entry.Changes);

        Assert.Equal("Lunch 2026-11-02 17:00-2026-11-02 18:00", change.Before);
        Assert.Equal("Lunch was shorter.", change.Reason);
        Assert.Equal("manager", change.By);
        Assert.Equal("Say why the time is removed.", Assert.Single(removed.Errors));
        Assert.Contains((TimeEntryChangeKind.Edited, "Lunch was shorter."), kit.Changes);
    }

    [Fact]
    public async Task AnInsertedEntry_TakesItsPlaceInTheDay_CuttingTheTimeItCovers_AndKeepsWhatItWas()
    {
        // Arrange (Ana works from 9:00 and is still at it at 15:00; she logs 30 minutes of ticket work from 14:00)
        await using var kit = await Kit.CreateAsync();
        var payable = await kit.CategoryAsync("Payable");
        var work = await kit.StageAsync("Work", payable);
        var tickets = await kit.StageAsync("Tickets", payable);

        await kit.SwitchAsync(work, 0);
        kit.Now = _nine.AddHours(6);

        // Act
        var inserted = await kit.InsertAsync(new TimeEntry { UserId = "ana", UserName = "ana", StageId = tickets.ItemId, StartUtc = _nine.AddHours(5), EndUtc = _nine.AddHours(5.5), Source = TimeTrackerConstants.Sources.Ticket, SourceRef = "Ticket:t1", Note = "Called back" });
        var entries = await kit.EntriesAsync();
        var totals = Assert.Single(await kit.TotalsAsync(byDay: false));

        // Assert
        Assert.True(inserted.Succeeded, string.Join(" ", inserted.Errors));
        (string, DateTime, DateTime?, string)[] expected =
        [
            (work.ItemId, _nine, _nine.AddHours(5), null),
            (tickets.ItemId, _nine.AddHours(5), _nine.AddHours(5.5), "Ticket:t1"),
            (work.ItemId, _nine.AddHours(5.5), null, null),
        ];
        Assert.Equal(expected, entries.Select(entry => (entry.StageId, entry.StartUtc, entry.EndUtc, entry.SourceRef)));
        Assert.Equal("Called back", entries[1].Note);
        Assert.Equal("Work 2026-11-02 14:00-open", Assert.Single(entries[0].Changes).Before);
        Assert.Equal("Logged time", entries[0].Changes[0].Reason);
        Assert.Equal(360, totals.TotalMinutes);
        Assert.Equal(360m, totals.MinutesByCategory[payable.ItemId]);
        Assert.Contains((TimeEntryChangeKind.Edited, "Logged time"), kit.Changes);
        Assert.Equal(2, kit.Changes.Count(change => change is (TimeEntryChangeKind.Created, "Logged time")));
    }

    [Fact]
    public async Task AnInsertedEntry_ReplacesTimeItCoversWhole_ButNeverCutsItsOwnSourceOrAnotherClocks()
    {
        // Arrange (lunch 12:00-12:30 inside an insert of 11:30-13:00; ticket time 14:00-14:30; the clock's time 15:00-16:00)
        await using var kit = await Kit.CreateAsync();
        var work = await kit.StageAsync("Work");
        var lunch = await kit.StageAsync("Lunch");
        var tickets = await kit.StageAsync("Tickets");

        kit.Now = _nine.AddHours(8);
        await kit.Harness.RunAsync(services => services.GetRequiredService<ITimeTrackerService>().AddAsync(new TimeEntry { UserId = "ana", StageId = lunch.ItemId, StartUtc = _nine.AddHours(3), EndUtc = _nine.AddHours(3.5), Source = TimeTrackerConstants.Sources.Self }, "manager", "Lunch"));
        var t1 = await kit.InsertAsync(new TimeEntry { UserId = "ana", StageId = tickets.ItemId, StartUtc = _nine.AddHours(5), EndUtc = _nine.AddHours(5.5), Source = TimeTrackerConstants.Sources.Ticket, SourceRef = "Ticket:t1" });

        // Act
        var covering = await kit.InsertAsync(new TimeEntry { UserId = "ana", StageId = work.ItemId, StartUtc = _nine.AddHours(2.5), EndUtc = _nine.AddHours(4), Source = TimeTrackerConstants.Sources.Manager });
        var sameSource = await kit.InsertAsync(new TimeEntry { UserId = "ana", StageId = tickets.ItemId, StartUtc = _nine.AddHours(5.25), EndUtc = _nine.AddHours(6), Source = TimeTrackerConstants.Sources.Ticket, SourceRef = "Ticket:t2" });
        var future = await kit.InsertAsync(new TimeEntry { UserId = "ana", StageId = tickets.ItemId, StartUtc = _nine.AddHours(7.5), EndUtc = _nine.AddHours(9), Source = TimeTrackerConstants.Sources.Ticket, SourceRef = "Ticket:t2" });
        await kit.SyncAsync(new TimeEntry { StageId = work.ItemId, StartUtc = _nine.AddHours(6), EndUtc = _nine.AddHours(7) });
        var overClock = await kit.InsertAsync(new TimeEntry { UserId = "ana", StageId = tickets.ItemId, StartUtc = _nine.AddHours(6.25), EndUtc = _nine.AddHours(6.75), Source = TimeTrackerConstants.Sources.Ticket, SourceRef = "Ticket:t2" });
        var entries = await kit.EntriesAsync();

        // Assert
        Assert.True(t1.Succeeded && covering.Succeeded, string.Join(" ", t1.Errors.Concat(covering.Errors)));
        Assert.StartsWith("It overlaps other time from", Assert.Single(sameSource.Errors));
        Assert.Equal("Time can't be recorded in the future.", Assert.Single(future.Errors));
        Assert.Equal("This time comes from the time clock; correct it there.", Assert.Single(overClock.Errors));
        Assert.Equal([work.ItemId, tickets.ItemId, work.ItemId], entries.Select(entry => entry.StageId));
        Assert.Contains((TimeEntryChangeKind.Deleted, "Logged time"), kit.Changes);
    }

    [Fact]
    public async Task TheStageAndCategoryNames_AreRequired_AndUnique()
    {
        await using var kit = await Kit.CreateAsync();

        await kit.CategoryAsync("Payable");

        var duplicate = await kit.Harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<TimeCategoryManager>();
            var category = await manager.NewAsync();

            category.Name = " payable ";

            return await manager.ValidateAsync(category);
        }, commit: false);

        Assert.False(duplicate.Succeeded);
        Assert.Equal("Another category is called payable.", Assert.Single(duplicate.Errors).ErrorMessage);
    }

    [Fact]
    public async Task TheRecipeStep_SetsUpCategoriesAndStages_ByName_AndRunningItAgainChangesNothing()
    {
        await using var kit = await Kit.CreateAsync();
        var step = System.Text.Json.Nodes.JsonNode.Parse("""
            {
              "name": "TimeTracker",
              "Categories": [ { "name": "Payable", "code": "PAY" }, { "name": "Billable", "position": 2 } ],
              "Stages": [
                { "name": "Work", "code": "WORK", "categories": [ "Payable", "Billable" ] },
                { "name": "Lunch", "categories": [ "Unknown" ] }
              ]
            }
            """).AsObject();

        var errors = new List<string>();

        for (var run = 0; run < 2; run++)
        {
            await kit.Harness.RunAsync(async services =>
            {
                var users = new Mock<Microsoft.AspNetCore.Identity.UserManager<global::OrchardCore.Users.IUser>>(Mock.Of<Microsoft.AspNetCore.Identity.IUserStore<global::OrchardCore.Users.IUser>>(), null, null, null, null, null, null, null, null);
                var recipe = ActivatorUtilities.CreateInstance<CrestApps.OrchardCore.TimeTracker.Recipes.TimeTrackerRecipeStep>(services, users.Object);
                var context = new global::OrchardCore.Recipes.Models.RecipeExecutionContext { Name = TimeTrackerConstants.RecipeStepName, Step = step.DeepClone().AsObject() };

                await recipe.ExecuteAsync(context);
                errors.AddRange(context.Errors);
            });
        }

        var (categories, stages) = await kit.Harness.RunAsync(async services => (await services.GetRequiredService<TimeCategoryManager>().GetAllAsync(), await services.GetRequiredService<TimeStageManager>().GetAllAsync()), commit: false);
        var work = Assert.Single(stages, stage => stage.Name == "Work");

        Assert.Equal(2, categories.Count());
        Assert.Equal(2, stages.Count());
        Assert.Equal(categories.Select(category => category.ItemId).Order(), work.CategoryIds.Order());
        Assert.Equal("WORK", work.Code);
        Assert.Equal(2, errors.Count(error => error.Contains("'Unknown'", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task TheRecipeStep_AddsAnEntryWhoseDatesArePlainStrings()
    {
        // Arrange: a date a recipe works out ([js: ...]) reaches the step as a string value, not as a JSON element.
        await using var kit = await Kit.CreateAsync();
        await kit.StageAsync("Work");

        var step = new System.Text.Json.Nodes.JsonObject
        {
            ["name"] = TimeTrackerConstants.RecipeStepName,
            ["Entries"] = new System.Text.Json.Nodes.JsonArray(new System.Text.Json.Nodes.JsonObject
            {
                ["userName"] = "ana",
                ["stage"] = "Work",
                ["startUtc"] = System.Text.Json.Nodes.JsonValue.Create("2026-11-02T14:00:00Z"),
                ["endUtc"] = System.Text.Json.Nodes.JsonValue.Create("2026-11-02T15:30:00Z"),
            }),
        };
        var errors = new List<string>();

        // Act
        await kit.Harness.RunAsync(async services =>
        {
            var user = Mock.Of<global::OrchardCore.Users.IUser>();
            var users = new Mock<Microsoft.AspNetCore.Identity.UserManager<global::OrchardCore.Users.IUser>>(Mock.Of<Microsoft.AspNetCore.Identity.IUserStore<global::OrchardCore.Users.IUser>>(), null, null, null, null, null, null, null, null);

            users.Setup(manager => manager.FindByNameAsync("ana")).ReturnsAsync(user);
            users.Setup(manager => manager.GetUserIdAsync(user)).ReturnsAsync("ana");

            var recipe = ActivatorUtilities.CreateInstance<CrestApps.OrchardCore.TimeTracker.Recipes.TimeTrackerRecipeStep>(services, users.Object);
            var context = new global::OrchardCore.Recipes.Models.RecipeExecutionContext { Name = TimeTrackerConstants.RecipeStepName, Step = step };

            await recipe.ExecuteAsync(context);
            errors.AddRange(context.Errors);
        });

        // Assert
        var entries = await kit.Harness.RunAsync(services => services.GetRequiredService<ITimeTrackerService>().ListAsync(new TimeEntryQuery { UserIds = ["ana"] }), commit: false);

        Assert.Empty(errors);
        Assert.Equal((_nine, _nine.AddHours(1.5)), (Assert.Single(entries).StartUtc, entries[0].EndUtc.Value));
    }

    [Fact]
    public async Task Sync_ReplacesOnlyItsOwnEntries_KeepsTheUnchangedOnes_AndWorksAroundOtherTime()
    {
        // Arrange (a manager recorded lunch from 12:00 to 12:30; the clock says work from 9:00 to 13:00)
        await using var kit = await Kit.CreateAsync();
        var work = await kit.StageAsync("Work");
        var lunch = await kit.StageAsync("Lunch");

        kit.Now = _nine.AddHours(6);

        var manual = await kit.Harness.RunAsync(services => services.GetRequiredService<ITimeTrackerService>().AddAsync(
            new TimeEntry { UserId = "ana", UserName = "ana", StageId = lunch.ItemId, StartUtc = _nine.AddHours(3), EndUtc = _nine.AddHours(3.5) }, "manager", "Lunch"));

        // Act
        var first = await kit.SyncAsync(new TimeEntry { StageId = work.ItemId, StartUtc = _nine, EndUtc = _nine.AddHours(4), SourceRef = "p1" });
        var firstIds = await kit.ManagedIdsAsync();
        var again = await kit.SyncAsync(new TimeEntry { StageId = work.ItemId, StartUtc = _nine, EndUtc = _nine.AddHours(4), SourceRef = "p1" });
        var againIds = await kit.ManagedIdsAsync();
        var shorter = await kit.SyncAsync(new TimeEntry { StageId = work.ItemId, StartUtc = _nine, EndUtc = _nine.AddHours(2), SourceRef = "p1" });
        var entries = await kit.Harness.RunAsync(services => services.GetRequiredService<ITimeTrackerService>().ListAsync(new TimeEntryQuery { UserIds = ["ana"] }), commit: false);

        // Assert
        Assert.True(manual.Succeeded, string.Join(" ", manual.Errors));
        Assert.True(first.Succeeded && again.Succeeded && shorter.Succeeded);
        Assert.Equal(2, firstIds.Count);
        Assert.Equal(firstIds, againIds);
        Assert.Equal([(_nine, _nine.AddHours(2)), (_nine.AddHours(3), _nine.AddHours(3.5))], entries.Select(entry => (entry.StartUtc, entry.EndUtc.Value)));
        Assert.Equal([Kit.ClockId, null], entries.Select(entry => entry.ManagedBy));
    }

    [Fact]
    public async Task TimeLeftOpenHere_EndsWhereTheOtherClocksTimeStarts()
    {
        // Ana switched to Work here at 9:00, and later the clock says she clocked in at 10:00.
        await using var kit = await Kit.CreateAsync();
        var work = await kit.StageAsync("Work");

        await kit.SwitchAsync(work, 0);

        kit.Now = _nine.AddHours(2);

        await kit.SyncAsync(new TimeEntry { StageId = work.ItemId, StartUtc = _nine.AddHours(1) });

        var entries = await kit.Harness.RunAsync(services => services.GetRequiredService<ITimeTrackerService>().ListAsync(new TimeEntryQuery { UserIds = ["ana"] }), commit: false);

        Assert.Equal([(_nine, (DateTime?)_nine.AddHours(1), null), (_nine.AddHours(1), null, Kit.ClockId)], entries.Select(entry => (entry.StartUtc, entry.EndUtc, entry.ManagedBy)));
        Assert.Contains((TimeEntryChangeKind.Ended, null), kit.Changes);
    }

    [Fact]
    public async Task ARangeSync_KeepsTheTimeBeforeItsRange_AndGoesOnWithTheEntryOfTheSameStage()
    {
        // Ana was available from 9:00; at 10:30 she took a call. Each sync only knows the last few minutes.
        await using var kit = await Kit.CreateAsync();
        var available = await kit.StageAsync("Available");
        var onCall = await kit.StageAsync("On a call");

        kit.Now = _nine.AddMinutes(30);
        await kit.RangeSyncAsync(_nine.AddMinutes(-10), [], new TimeEntry { StageId = available.ItemId, StartUtc = _nine });
        var first = Assert.Single(await kit.EntriesAsync());

        kit.Now = _nine.AddMinutes(90);
        await kit.RangeSyncAsync(_nine.AddMinutes(80), [], new TimeEntry { StageId = available.ItemId, StartUtc = _nine.AddMinutes(80), EndUtc = _nine.AddMinutes(90) }, new TimeEntry { StageId = onCall.ItemId, StartUtc = _nine.AddMinutes(90) });
        var entries = await kit.EntriesAsync();

        Assert.Equal([(available.ItemId, _nine, (DateTime?)_nine.AddMinutes(90)), (onCall.ItemId, _nine.AddMinutes(90), null)], entries.Select(entry => (entry.StageId, entry.StartUtc, entry.EndUtc)));
        Assert.Equal(first.ItemId, entries[0].ItemId);
    }

    // Cut in two, only its first piece would say that it is billed, and the rest would be billed again.
    [Theory]
    [InlineData(1, 2)]
    [InlineData(0, 1)]
    [InlineData(0, 4)]
    public async Task BilledTime_IsntCutAroundOtherTime_UntilItsInvoiceLetsItGo(int from, int to)
    {
        // Arrange: four hours of work, billed.
        await using var kit = await Kit.CreateAsync();
        var work = await kit.StageAsync("Work");
        var other = await kit.StageAsync("Other");
        kit.Now = _nine.AddHours(6);
        await kit.InsertAsync(new TimeEntry { UserId = "ana", StageId = work.ItemId, StartUtc = _nine, EndUtc = _nine.AddHours(4), Source = TimeTrackerConstants.Sources.Manager });
        var id = Assert.Single(await kit.EntriesAsync()).ItemId;
        await kit.SetBilledAsync(id, "invoice-1");

        // Act
        var refused = await kit.InsertAsync(Cut());
        var kept = Assert.Single(await kit.EntriesAsync());
        await kit.SetBilledAsync(id, null);
        var accepted = await kit.InsertAsync(Cut());

        // Assert
        Assert.StartsWith("It overlaps time from", Assert.Single(refused.Errors), StringComparison.Ordinal);
        Assert.Equal((id, _nine, (DateTime?)_nine.AddHours(4), "invoice-1"), (kept.ItemId, kept.StartUtc, kept.EndUtc, kept.BilledInvoiceId));
        Assert.True(accepted.Succeeded, string.Join(" ", accepted.Errors));

        TimeEntry Cut()
            => new() { UserId = "ana", StageId = other.ItemId, StartUtc = _nine.AddHours(from), EndUtc = _nine.AddHours(to), Source = TimeTrackerConstants.Sources.Ticket, SourceRef = "Ticket:t1" };
    }

    // A clock says something else than what was billed: that entry stays as it is, and the rest of what the clock says is
    // kept around it.
    [Theory]
    [InlineData("shorter")]
    [InlineData("gone")]
    [InlineData("longer")]
    [InlineData("overridden")]
    [InlineData("its range")]
    public async Task ASync_LeavesBilledTimeAsItIs_AndKeepsTheRestAroundIt(string change)
    {
        // Arrange: four hours of work by a clock, billed.
        await using var kit = await Kit.CreateAsync();
        var work = await kit.StageAsync("Work");
        var onCall = await kit.StageAsync("On a call");
        kit.Now = _nine.AddHours(6);

        if (change == "its range")
        {
            await kit.RangeSyncAsync(_nine.AddMinutes(-10), [], new TimeEntry { StageId = work.ItemId, StartUtc = _nine, EndUtc = _nine.AddHours(4) });
        }
        else
        {
            await kit.SyncAsync(new TimeEntry { StageId = work.ItemId, StartUtc = _nine, EndUtc = _nine.AddHours(4) });
        }

        var id = Assert.Single(await kit.EntriesAsync()).ItemId;
        Assert.True((await kit.SetBilledAsync(id, "invoice-1")).Succeeded);

        // Act
        var result = change switch
        {
            "shorter" => await kit.SyncAsync(new TimeEntry { StageId = work.ItemId, StartUtc = _nine, EndUtc = _nine.AddHours(2) }),
            "gone" => await kit.SyncAsync(),
            "longer" => await kit.SyncAsync(new TimeEntry { StageId = work.ItemId, StartUtc = _nine, EndUtc = _nine.AddHours(5) }),
            _ => await kit.RangeSyncAsync(_nine.AddHours(3), [Kit.ClockId], new TimeEntry { StageId = onCall.ItemId, StartUtc = _nine.AddHours(3), EndUtc = _nine.AddHours(5) }),
        };

        // Assert
        var entries = await kit.EntriesAsync();
        (string, DateTime, DateTime?)[] rest = change switch
        {
            "longer" => [(work.ItemId, _nine.AddHours(4), _nine.AddHours(5))],
            "overridden" or "its range" => [(onCall.ItemId, _nine.AddHours(4), _nine.AddHours(5))],
            _ => [],
        };
        var billed = Assert.Single(entries, entry => entry.ItemId == id);
        Assert.True(result.Succeeded, string.Join(" ", result.Errors));
        Assert.Equal((_nine, (DateTime?)_nine.AddHours(4), "invoice-1"), (billed.StartUtc, billed.EndUtc, billed.BilledInvoiceId));
        Assert.Equal(rest, entries.Where(entry => entry.ItemId != id).Select(entry => (entry.StageId, entry.StartUtc, entry.EndUtc)));
    }

    // The entry before the range goes on into it, but not over time on an invoice.
    [Fact]
    public async Task ASyncOfARange_GoesOnWithTheEntryBeforeIt_AroundBilledTime()
    {
        // Arrange: work until 10:30, and a visit from 11:00 to 12:00 that is billed.
        await using var kit = await Kit.CreateAsync();
        var work = await kit.StageAsync("Work");
        var visit = await kit.StageAsync("Visit");
        kit.Now = _nine.AddHours(6);
        await kit.RangeSyncAsync(_nine.AddMinutes(-10), [], new TimeEntry { StageId = work.ItemId, StartUtc = _nine, EndUtc = _nine.AddMinutes(90) });
        var id = Assert.Single(await kit.EntriesAsync()).ItemId;
        await kit.InsertAsync(new TimeEntry { UserId = "ana", StageId = visit.ItemId, StartUtc = _nine.AddHours(2), EndUtc = _nine.AddHours(3), Source = TimeTrackerConstants.Sources.Manager });
        Assert.True((await kit.SetBilledAsync(Assert.Single(await kit.EntriesAsync(), entry => entry.StageId == visit.ItemId).ItemId, "invoice-1")).Succeeded);

        // Act: from 10:00 on it was all work, until 13:00; then the same again.
        await kit.RangeSyncAsync(_nine.AddHours(1), [], new TimeEntry { StageId = work.ItemId, StartUtc = _nine.AddHours(1), EndUtc = _nine.AddHours(4) });
        var once = await kit.EntriesAsync();
        await kit.RangeSyncAsync(_nine.AddHours(1), [], new TimeEntry { StageId = work.ItemId, StartUtc = _nine.AddHours(1), EndUtc = _nine.AddHours(4) });
        var twice = await kit.EntriesAsync();

        // Assert
        (string, DateTime, DateTime?, string, string)[] expected =
        [
            (work.ItemId, _nine, _nine.AddHours(2), null, null),
            (visit.ItemId, _nine.AddHours(2), _nine.AddHours(3), "invoice-1", null),
            (work.ItemId, _nine.AddHours(3), _nine.AddHours(4), null, id),
        ];
        Assert.Equal(expected, once.Select(entry => (entry.StageId, entry.StartUtc, entry.EndUtc, entry.BilledInvoiceId, entry.OriginId)));
        Assert.Equal(expected, twice.Select(entry => (entry.StageId, entry.StartUtc, entry.EndUtc, entry.BilledInvoiceId, entry.OriginId)));
        Assert.Equal(id, twice[0].ItemId);
    }

    // Whoever counts time only for so long after it was done counts from the day an invoice let it go.
    [Fact]
    public async Task TimeAnInvoiceLetsGo_SaysWhen_AndSoDoItsPieces()
    {
        // Arrange
        await using var kit = await Kit.CreateAsync();
        var work = await kit.StageAsync("Work");
        var other = await kit.StageAsync("Other");
        kit.Now = _nine.AddHours(6);
        await kit.InsertAsync(new TimeEntry { UserId = "ana", StageId = work.ItemId, StartUtc = _nine, EndUtc = _nine.AddHours(4), Source = TimeTrackerConstants.Sources.Manager });
        var id = Assert.Single(await kit.EntriesAsync()).ItemId;
        await kit.SetBilledAsync(id, "invoice-1");
        var billed = Assert.Single(await kit.EntriesAsync());

        // Act
        kit.Now = _nine.AddDays(100);
        await kit.SetBilledAsync(id, null);
        kit.Now = _nine.AddDays(101);
        await kit.SetBilledAsync(id, null);
        await kit.InsertAsync(new TimeEntry { UserId = "ana", StageId = other.ItemId, StartUtc = _nine.AddHours(1), EndUtc = _nine.AddHours(2), Source = "tickets" });

        // Assert
        Assert.Null(billed.ReleasedUtc);
        Assert.Equal(
            [(DateTime?)_nine.AddDays(100), null, _nine.AddDays(100)],
            (await kit.EntriesAsync()).Select(entry => entry.ReleasedUtc));
    }

    // The rest of an entry was logged when the entry was, however late it is cut.
    [Fact]
    public async Task ThePiecesOfASplitEntry_WereLoggedWhenItWas()
    {
        // Arrange
        await using var kit = await Kit.CreateAsync();
        var work = await kit.StageAsync("Work");
        var other = await kit.StageAsync("Other");
        kit.Now = _nine.AddHours(6);
        await kit.InsertAsync(new TimeEntry { UserId = "ana", StageId = work.ItemId, StartUtc = _nine, EndUtc = _nine.AddHours(4), Source = TimeTrackerConstants.Sources.Manager });

        // Act
        kit.Now = _nine.AddDays(100);
        await kit.InsertAsync(new TimeEntry { UserId = "ana", StageId = other.ItemId, StartUtc = _nine.AddHours(1), EndUtc = _nine.AddHours(2), Source = TimeTrackerConstants.Sources.Ticket, SourceRef = "Ticket:t1" });

        // Assert
        var pieces = (await kit.EntriesAsync()).Where(entry => entry.StageId == work.ItemId).ToList();
        Assert.Equal(2, pieces.Count);
        Assert.All(pieces, piece => Assert.Equal(_nine.AddHours(6), piece.CreatedUtc));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ThePiecesOfASplitEntry_KeepTheIdOfTheEntryTheyWereCutFrom(bool bySync)
    {
        // Arrange: four hours of work, of a manager or of a clock.
        await using var kit = await Kit.CreateAsync();
        var work = await kit.StageAsync("Work");
        var other = await kit.StageAsync("Other");
        kit.Now = _nine.AddHours(6);

        if (bySync)
        {
            await kit.SyncAsync(new TimeEntry { StageId = work.ItemId, StartUtc = _nine, EndUtc = _nine.AddHours(4) });
        }
        else
        {
            await kit.InsertAsync(new TimeEntry { UserId = "ana", StageId = work.ItemId, StartUtc = _nine, EndUtc = _nine.AddHours(4), Source = TimeTrackerConstants.Sources.Manager });
        }

        var first = Assert.Single(await kit.EntriesAsync());

        // Act: cut in two, and its second piece in two again; the clock then says the same as before.
        foreach (var hour in new[] { 1.0, 2.5 })
        {
            var cut = new TimeEntry { UserId = "ana", StageId = other.ItemId, StartUtc = _nine.AddHours(hour), EndUtc = _nine.AddHours(hour + 0.5), Source = TimeTrackerConstants.Sources.Ticket, SourceRef = "Ticket:t1" };
            var result = bySync ? await kit.RangeSyncAsync(cut.StartUtc, [Kit.ClockId], cut) : await kit.InsertAsync(cut);
            Assert.True(result.Succeeded, string.Join(" ", result.Errors));

            if (bySync)
            {
                await kit.SyncAsync(new TimeEntry { StageId = work.ItemId, StartUtc = _nine, EndUtc = _nine.AddHours(4) });
            }
        }

        var pieces = (await kit.EntriesAsync()).Where(entry => entry.StageId == work.ItemId).OrderBy(entry => entry.StartUtc).ToList();

        // Assert
        Assert.Equal([_nine, _nine.AddHours(1.5), _nine.AddHours(3)], pieces.Select(entry => entry.StartUtc));
        Assert.Equal(first.ItemId, pieces[0].ItemId);
        Assert.Equal([null, first.ItemId, first.ItemId], pieces.Select(entry => System.Text.Json.JsonSerializer.SerializeToNode(entry)["OriginId"]?.GetValue<string>()));
    }

    [Fact]
    public async Task ASyncThatOverridesAnotherClock_CutsItsTime_AndThatClocksNextSyncGoesAroundIt()
    {
        // The time clock says Ana works from 9:00; the contact center says she was on a call from 10:00 to 10:30.
        await using var kit = await Kit.CreateAsync();
        var work = await kit.StageAsync("Work");
        var onCall = await kit.StageAsync("On a call");

        kit.Now = _nine.AddHours(2);
        await kit.SyncAsync(new TimeEntry { StageId = work.ItemId, StartUtc = _nine });
        await kit.RangeSyncAsync(_nine.AddMinutes(50), [Kit.ClockId], new TimeEntry { StageId = onCall.ItemId, StartUtc = _nine.AddHours(1), EndUtc = _nine.AddMinutes(90) });
        var cut = await kit.EntriesAsync();

        await kit.SyncAsync(new TimeEntry { StageId = work.ItemId, StartUtc = _nine });
        var again = await kit.EntriesAsync();

        (string, DateTime, DateTime?, string)[] expected =
        [
            (work.ItemId, _nine, _nine.AddHours(1), Kit.ClockId),
            (onCall.ItemId, _nine.AddHours(1), _nine.AddMinutes(90), Kit.CallsId),
            (work.ItemId, _nine.AddMinutes(90), null, Kit.ClockId),
        ];

        Assert.Equal(expected, cut.Select(entry => (entry.StageId, entry.StartUtc, entry.EndUtc, entry.ManagedBy)));
        Assert.Equal(expected, again.Select(entry => (entry.StageId, entry.StartUtc, entry.EndUtc, entry.ManagedBy)));
    }

    [Fact]
    public async Task TimeKeptByAnotherClock_CantBeSwitchedChangedOrRemovedHere()
    {
        await using var kit = await Kit.CreateAsync(clockKeepsAna: true);
        var work = await kit.StageAsync("Work");

        kit.Now = _nine.AddHours(6);

        await kit.SyncAsync(new TimeEntry { StageId = work.ItemId, StartUtc = _nine, EndUtc = _nine.AddHours(4) });

        var entry = Assert.Single(await kit.Harness.RunAsync(services => services.GetRequiredService<ITimeTrackerService>().ListAsync(new TimeEntryQuery { UserIds = ["ana"] }), commit: false));
        var switched = await kit.Harness.RunAsync(services => services.GetRequiredService<ITimeTrackerService>().SwitchAsync("ana", "ana", work.ItemId, TimeTrackerConstants.Sources.Self, "ana"));
        var changed = await kit.Harness.RunAsync(services => services.GetRequiredService<ITimeTrackerService>().UpdateAsync(entry.ItemId, work.ItemId, _nine, _nine.AddHours(3), null, "manager", "Left early."));
        var removed = await kit.Harness.RunAsync(services => services.GetRequiredService<ITimeTrackerService>().DeleteAsync(entry.ItemId, "manager", "Wrong day."));

        var clockOut = await kit.Harness.RunAsync(services => services.GetRequiredService<ITimeTrackerService>().ClockOutAsync("ana", "ana"));

        Assert.Equal("Your time is kept by the time clock.", Assert.Single(switched.Errors));
        Assert.Equal("Not clocked in.", Assert.Single(clockOut.Errors));
        Assert.Equal("This time comes from the time clock; correct it there.", Assert.Single(changed.Errors));
        Assert.Equal("This time comes from the time clock; correct it there.", Assert.Single(removed.Errors));
    }

    [Fact]
    public async Task TheHoursByCategoryReport_WithoutTime_SaysSo_AndItsExportIsEmpty()
    {
        await using var kit = await Kit.CreateAsync();
        await kit.CategoryAsync("Payable");

        var document = await kit.ReportAsync(_nine.Date, _nine.Date.AddDays(1).AddTicks(-1));
        var export = await kit.ReportAsync(_nine.Date, _nine.Date.AddDays(1).AddTicks(-1), mode: ReportRunMode.Export);

        var section = Assert.Single(document.Sections);
        Assert.Equal("Hours by category", section.Title);
        Assert.Equal("No time in these days.", section.EmptyMessage);
        Assert.False(export.HasContent);
    }

    [Fact]
    public async Task TheHoursByCategoryReport_HasAColumnPerCategory_AndAnEveryoneTotal()
    {
        await using var kit = await Kit.CreateAsync();
        var payable = await kit.CategoryAsync("Payable");
        var breaks = await kit.CategoryAsync("Break");
        var work = await kit.StageAsync("Work", payable);
        var lunch = await kit.StageAsync("Lunch", breaks);

        // 9:00 work, 12:00 lunch, 12:30 work, now 17:00.
        await kit.SwitchAsync(work, 0);
        await kit.SwitchAsync(lunch, 180);
        await kit.SwitchAsync(work, 210);
        kit.Now = _nine.AddMinutes(480);

        var document = await kit.ReportAsync(_nine.Date, _nine.Date.AddDays(1).AddTicks(-1));

        var table = document.Sections.Single(section => section.Rows.Count > 0);
        // Categories at the same position are ordered by name.
        Assert.Equal(["Person", "Break", "Payable", "Total"], table.Columns.Select(column => column.Label));
        Assert.Equal(["ana", Hours(0.5m), Hours(7.5m), Hours(8m)], table.Rows[0].Cells);
        Assert.Equal("Hours by category", table.Title);
        Assert.Equal(ReportRowKind.GrandTotal, table.Rows[^1].Kind);
        Assert.Equal(Hours(8m), table.Rows[^1].Cells[^1]);
    }

    [Fact]
    public async Task TheHoursByCategoryReport_AppliesTheSearchAndTheRowPerDay()
    {
        await using var kit = await Kit.CreateAsync();
        var payable = await kit.CategoryAsync("Payable");
        var work = await kit.StageAsync("Work", payable);

        await kit.SwitchAsync(work, 0);
        kit.Now = _nine.AddMinutes(60);

        var byDay = await kit.ReportAsync(_nine.Date, _nine.Date.AddDays(1).AddTicks(-1), byDay: true);
        var exported = await kit.ReportAsync(_nine.Date, _nine.Date.AddDays(1).AddTicks(-1), byDay: true, mode: ReportRunMode.Export);
        var nobody = await kit.ReportAsync(_nine.Date, _nine.Date.AddDays(1).AddTicks(-1), search: "bob");

        var table = byDay.Sections.Single(section => section.Rows.Count > 0);
        Assert.Equal(["Person", "Day", "Payable", "Total"], table.Columns.Select(column => column.Label));

        // On screen the day reads as the time report showed it; an export keeps a date that sorts.
        Assert.Equal(new DateTime(2026, 11, 2).ToString("ddd d MMM", CultureInfo.CurrentCulture), table.Rows[0].Cells[1]);
        Assert.Equal("2026-11-02", exported.Sections.Single(section => section.Rows.Count > 0).Rows[0].Cells[1]);
        Assert.Empty(nobody.Sections.SelectMany(section => section.Rows));
    }

    [Fact]
    public void TheHoursByCategoryReport_StartsOnThisWeek_MondayToSunday()
    {
        var range = ReportDescriptor.Create<HoursByCategoryReport>().DefaultDateRange;

        // Thursday 5 November 2026.
        var (from, to) = range.Resolve(new DateTime(2026, 11, 5, 10, 0, 0));

        Assert.Equal(ReportDateRangePeriod.ThisWeek, range.Period);
        Assert.Equal(new DateTime(2026, 11, 2), from);
        Assert.Equal(new DateTime(2026, 11, 9).AddTicks(-1), to);
    }

    [Fact]
    public async Task TheHoursByCategoryReport_ReadsItsPeriod_InTheSiteTimeZone()
    {
        await using var kit = await Kit.CreateAsync();
        var payable = await kit.CategoryAsync("Payable");
        var work = await kit.StageAsync("Work", payable);

        // Monday 22:00 to 23:00 in New York, which is Tuesday 3:00 to 4:00 UTC.
        await kit.SwitchAsync(work, 780);
        kit.Now = _nine.AddMinutes(840);

        // The person picks whole days in their own time zone, UTC. The time tracker counts days in New York, as the
        // time report did, so Monday holds the hour and Tuesday doesn't, although in UTC the hour is on Tuesday.
        var monday = await kit.ReportAsync(_nine.Date, _nine.Date.AddDays(1).AddTicks(-1), personTimeZone: TimeZoneInfo.Utc);
        var tuesday = await kit.ReportAsync(_nine.Date.AddDays(1), _nine.Date.AddDays(2).AddTicks(-1), personTimeZone: TimeZoneInfo.Utc);

        Assert.Equal(Hours(1m), monday.Sections.Single(section => section.Rows.Count > 0).Rows[0].Cells[^1]);
        Assert.Empty(tuesday.Sections.SelectMany(section => section.Rows));
    }

    // Hours as every time page writes them: a decimal number in the current culture.
    private static string Hours(decimal hours)
        => hours.ToString("0.00", CultureInfo.CurrentCulture);

    private sealed class Kit : IAsyncDisposable
    {
        public CalendarTestHarness Harness { get; private set; }

        public DateTime Now { get; set; } = _nine;

        public List<(TimeEntryChangeKind Kind, string Reason)> Changes { get; } = [];

        public const string ClockId = "Workforce.TimeClock";

        public const string CallsId = "Workforce.ContactCenter";

        public static async Task<Kit> CreateAsync(bool clockKeepsAna = false)
        {
            var kit = new Kit();
            var externalClock = new Mock<IExternalTimeClock>();

            externalClock.Setup(c => c.FindAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((string userId, CancellationToken _) => clockKeepsAna && userId == "ana" ? new ExternalTimeClockInfo { Id = ClockId, Name = "the time clock", Url = "/my-work" } : null);
            externalClock.Setup(c => c.FindByIdAsync(ClockId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new ExternalTimeClockInfo { Id = ClockId, Name = "the time clock", Url = "/my-work" });
            var clock = new Mock<global::OrchardCore.Modules.IClock>();
            var observer = new Mock<ITimeEntryObserver>();

            clock.SetupGet(c => c.UtcNow).Returns(() => kit.Now);
            observer.Setup(o => o.OnChangedAsync(It.IsAny<TimeEntryChangeKind>(), It.IsAny<TimeEntry>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .Callback((TimeEntryChangeKind kind, TimeEntry _, string _, string _, string reason, CancellationToken _) => kit.Changes.Add((kind, reason)))
                .Returns(Task.CompletedTask);

            kit.Harness = await CalendarTestHarness.CreateAsync(
                services =>
                {
                    services.AddTimeTrackerCore();
                    services.AddSingleton(clock.Object);
                    services.AddSingleton(observer.Object);
                    services.AddSingleton(externalClock.Object);
                },
                TimeTrackerIndexSchema.CreateAsync,
                [new TimeTrackerIndexProvider(), new TimeCategoryIndexProvider(), new TimeStageIndexProvider()],
                [TimeTrackerConstants.CollectionName]);

            return kit;
        }

        public Task<TimeCategory> CategoryAsync(string name, decimal factor = 1)
            => Harness.RunAsync(async services =>
            {
                var manager = services.GetRequiredService<TimeCategoryManager>();
                var category = await manager.NewAsync();

                category.Name = name;
                category.Factor = factor;
                Assert.True((await manager.ValidateAsync(category)).Succeeded);
                await manager.CreateAsync(category);

                return category;
            });

        public Task<TimeStage> StageAsync(string name, params TimeCategory[] categories)
            => Harness.RunAsync(async services =>
            {
                var manager = services.GetRequiredService<TimeStageManager>();
                var stage = await manager.NewAsync();

                stage.Name = name;
                stage.CategoryIds = [.. categories.Select(category => category.ItemId)];
                await manager.CreateAsync(stage);

                return stage;
            });

        public async Task SwitchAsync(TimeStage stage, int minutesAfterNine)
        {
            Now = _nine.AddMinutes(minutesAfterNine);

            var result = await Harness.RunAsync(services => services.GetRequiredService<ITimeTrackerService>().SwitchAsync("ana", "ana", stage.ItemId, TimeTrackerConstants.Sources.Self, "ana"));

            Assert.True(result.Succeeded, string.Join(" ", result.Errors));
        }

        public Task<TimeTrackerResult> SyncAsync(params TimeEntry[] desired)
            => Harness.RunAsync(services => services.GetRequiredService<ITimeTrackerService>().SyncAsync(new TimeEntrySync
            {
                UserId = "ana",
                UserName = "ana",
                ManagedBy = ClockId,
                Source = TimeTrackerConstants.Sources.Kiosk,
                FromUtc = _nine.AddDays(-1),
                ToUtc = _nine.AddDays(1),
                BuildAsync = _ => Task.FromResult<IReadOnlyList<TimeEntry>>(desired),
            }));

        // A sync that owns only its range, from a start to now, like the contact center's.
        public Task<TimeTrackerResult> RangeSyncAsync(DateTime fromUtc, string[] overrides, params TimeEntry[] desired)
            => Harness.RunAsync(services => services.GetRequiredService<ITimeTrackerService>().SyncAsync(new TimeEntrySync
            {
                UserId = "ana",
                UserName = "ana",
                ManagedBy = CallsId,
                Source = TimeTrackerConstants.Sources.ContactCenter,
                FromUtc = fromUtc,
                ToUtc = Now.AddMinutes(1),
                ReplacesRangeOnly = true,
                Overrides = overrides,
                BuildAsync = _ => Task.FromResult<IReadOnlyList<TimeEntry>>(desired),
            }));

        public Task<TimeTrackerResult> InsertAsync(TimeEntry entry)
            => Harness.RunAsync(services => services.GetRequiredService<ITimeTrackerService>().InsertAsync(entry, "ana", "Logged time"));

        public Task<TimeTrackerResult> SetBilledAsync(string id, string invoiceId)
            => Harness.RunAsync(services => services.GetRequiredService<ITimeTrackerService>().SetBilledAsync(id, invoiceId, "line-1"));

        public Task<IReadOnlyList<TimeEntry>> EntriesAsync()
            => Harness.RunAsync(services => services.GetRequiredService<ITimeTrackerService>().ListAsync(new TimeEntryQuery { UserIds = ["ana"] }), commit: false);

        public async Task<List<string>> ManagedIdsAsync()
            => [.. (await Harness.RunAsync(services => services.GetRequiredService<ITimeTrackerService>().ListAsync(new TimeEntryQuery { UserIds = ["ana"] }), commit: false))
                .Where(entry => entry.ManagedBy == ClockId)
                .Select(entry => entry.ItemId)];

        public Task<IReadOnlyList<TimeTotalsRow>> TotalsAsync(bool byDay, DateTime? from = null, DateTime? to = null)
            => Harness.RunAsync(services => services.GetRequiredService<ITimeTrackerService>().GetTotalsAsync(new TimeEntryQuery { UserIds = ["ana"], FromUtc = from, ToUtc = to }, "America/New_York", byDay), commit: false);

        // The report in New York, the site's time zone; the date range is in UTC, like the Reports date range filter's,
        // picked by a person in New York unless another time zone is given.
        public Task<ReportDocument> ReportAsync(DateTime fromUtc, DateTime toUtc, bool byDay = false, string search = null, ReportRunMode mode = ReportRunMode.Display, TimeZoneInfo personTimeZone = null)
            => Harness.RunAsync(services =>
            {
                var site = new Mock<ISite>();
                site.SetupGet(value => value.TimeZoneId).Returns("America/New_York");

                var siteService = new Mock<ISiteService>();
                siteService.Setup(value => value.GetSiteSettingsAsync()).ReturnsAsync(site.Object);

                var filter = new ReportFilter { ReportName = HoursByCategoryReport.Name };
                filter.SetDateRange(new ReportDateRange { FromUtc = fromUtc, ToUtc = toUtc, Key = "custom" });
                filter.Set<bool?>(HoursByCategoryReport.ByDayFilterKey, byDay ? true : null);
                filter.Set(HoursByCategoryReport.SearchFilterKey, search);

                var zone = personTimeZone ?? TimeZoneInfo.FindSystemTimeZoneById("America/New_York");
                var localClock = new Mock<ILocalClock>();
                localClock
                    .Setup(value => value.ConvertToLocalAsync(It.IsAny<DateTimeOffset>()))
                    .ReturnsAsync((DateTimeOffset value) => TimeZoneInfo.ConvertTime(value, zone));

                var report = new HoursByCategoryReport(
                    services.GetRequiredService<ITimeTrackerService>(),
                    services.GetRequiredService<TimeCategoryStore>(),
                    new TimeTrackerTimeZone(siteService.Object),
                    localClock.Object,
                    new PassThroughStringLocalizer<HoursByCategoryReport>());

                return report.RunAsync(new ReportContext(filter, mode));
            }, commit: false);

        public ValueTask DisposeAsync() => Harness.DisposeAsync();
    }
}
