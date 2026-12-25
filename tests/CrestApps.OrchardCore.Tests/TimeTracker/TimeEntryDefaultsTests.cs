using CrestApps.Core;
using CrestApps.OrchardCore.Rates.Models;
using CrestApps.OrchardCore.Rates.Services;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.TimeTracker;
using CrestApps.OrchardCore.TimeTracker.Core.Indexes;
using CrestApps.OrchardCore.TimeTracker.Core.Services;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace CrestApps.OrchardCore.Tests.TimeTracker;

/// <summary>
/// WP08-T01: new time gets a work role, from the record it is logged on, else from the person's default role on their
/// staff record; the role can be changed on the entry; locks keep a period's time from changing.
/// </summary>
public sealed class TimeEntryDefaultsTests
{
    // Monday 16 November 2026, noon in New York.
    private static readonly DateTime _noon = new(2026, 11, 16, 17, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Default_FromStaff()
    {
        // Arrange
        await using var kit = await Kit.CreateAsync(defaultWorkRoleId: "role-tech");
        var work = await kit.StageAsync("Work");

        // Act
        var switched = await kit.Harness.RunAsync(services => services.GetRequiredService<ITimeTrackerService>().SwitchAsync("ana", "ana", work.ItemId, TimeTrackerConstants.Sources.Self, "ana"));
        var added = await kit.Harness.RunAsync(services => services.GetRequiredService<ITimeTrackerService>().AddAsync(
            new TimeEntry { UserId = "ana", UserName = "ana", StageId = work.ItemId, WorkRoleId = "role-seng", StartUtc = _noon.AddHours(-5), EndUtc = _noon.AddHours(-4) }, "manager", "Forgot to log it."));

        // Assert
        Assert.True(switched.Succeeded, string.Join(" ", switched.Errors));
        Assert.Equal("role-tech", switched.Entry.WorkRoleId);
        Assert.True(added.Succeeded, string.Join(" ", added.Errors));
        Assert.Equal("role-seng", added.Entry.WorkRoleId);
    }

    [Fact]
    public async Task SubjectDefault_BeatsTheStaffDefault_AndFillsTheStage()
    {
        // Arrange
        await using var kit = await Kit.CreateAsync(defaultWorkRoleId: "role-tech", subject: new TimeEntryDefaults { WorkRoleId = "role-pm" });
        var work = await kit.StageAsync("Work");
        kit.Subject.StageId = work.ItemId;

        // Act: an entry logged on a record with no stage of its own.
        var added = await kit.Harness.RunAsync(services => services.GetRequiredService<ITimeTrackerService>().AddAsync(
            new TimeEntry { UserId = "ana", UserName = "ana", Source = "Project", SourceRef = "ProjectTask:t1", StartUtc = _noon.AddHours(-3), EndUtc = _noon.AddHours(-2) }, "ana", null));

        // Assert
        Assert.True(added.Succeeded, string.Join(" ", added.Errors));
        Assert.Equal(("role-pm", work.ItemId), (added.Entry.WorkRoleId, added.Entry.StageId));
    }

    [Fact]
    public async Task NoStaffRecord_NoWorkRole()
    {
        // Arrange
        await using var kit = await Kit.CreateAsync(defaultWorkRoleId: null);
        var work = await kit.StageAsync("Work");

        // Act
        var switched = await kit.Harness.RunAsync(services => services.GetRequiredService<ITimeTrackerService>().SwitchAsync("ana", "ana", work.ItemId, TimeTrackerConstants.Sources.Self, "ana"));

        // Assert
        Assert.True(switched.Succeeded);
        Assert.Null(switched.Entry.WorkRoleId);
    }

    [Fact]
    public async Task SetWorkRole_KeepsTheChange_AndIsFoundByTheFilter()
    {
        // Arrange
        await using var kit = await Kit.CreateAsync(defaultWorkRoleId: "role-tech");
        var work = await kit.StageAsync("Work");
        var added = await kit.Harness.RunAsync(services => services.GetRequiredService<ITimeTrackerService>().AddAsync(
            new TimeEntry { UserId = "ana", UserName = "ana", StageId = work.ItemId, StartUtc = _noon.AddHours(-3), EndUtc = _noon.AddHours(-2) }, "manager", "Logged late."));

        // Act
        var noReason = await kit.Harness.RunAsync(services => services.GetRequiredService<ITimeTrackerService>().SetWorkRoleAsync(added.Entry.ItemId, "role-seng", "manager", null));
        var changed = await kit.Harness.RunAsync(services => services.GetRequiredService<ITimeTrackerService>().SetWorkRoleAsync(added.Entry.ItemId, "role-seng", "manager", "Escalated work."));
        var byRole = await kit.Harness.RunAsync(services => services.GetRequiredService<ITimeTrackerService>().ListAsync(new TimeEntryQuery { WorkRoleId = "role-seng" }), commit: false);
        var open = await kit.Harness.RunAsync(services => services.GetRequiredService<ITimeTrackerService>().ListAsync(new TimeEntryQuery { ApprovalState = TimeEntryApprovalState.Open }), commit: false);

        // Assert
        Assert.Equal("Say why the time is changed.", Assert.Single(noReason.Errors));
        Assert.True(changed.Succeeded, string.Join(" ", changed.Errors));
        Assert.Equal("Escalated work.", Assert.Single(changed.Entry.Changes).Reason);
        Assert.Equal(added.Entry.ItemId, Assert.Single(byRole).ItemId);
        Assert.Single(open);
    }

    [Fact]
    public async Task ALock_RefusesAddingChangingAndRemovingTimeInItsSpan()
    {
        // Arrange: Ana's time before 10:00 on the day is locked.
        await using var kit = await Kit.CreateAsync(defaultWorkRoleId: null);
        var work = await kit.StageAsync("Work");
        var before = await kit.Harness.RunAsync(services => services.GetRequiredService<ITimeTrackerService>().AddAsync(
            new TimeEntry { UserId = "ana", UserName = "ana", StageId = work.ItemId, StartUtc = _noon.AddHours(-4), EndUtc = _noon.AddHours(-3) }, "manager", "Logged late."));
        kit.LockedUntilUtc = _noon.AddHours(-2);

        // Act
        var add = await kit.Harness.RunAsync(services => services.GetRequiredService<ITimeTrackerService>().AddAsync(
            new TimeEntry { UserId = "ana", UserName = "ana", StageId = work.ItemId, StartUtc = _noon.AddHours(-3), EndUtc = _noon.AddHours(-2.5) }, "manager", "More."));
        var update = await kit.Harness.RunAsync(services => services.GetRequiredService<ITimeTrackerService>().UpdateAsync(before.Entry.ItemId, work.ItemId, _noon.AddHours(-4), _noon.AddHours(-3.5), null, "manager", "Shorter."));
        var delete = await kit.Harness.RunAsync(services => services.GetRequiredService<ITimeTrackerService>().DeleteAsync(before.Entry.ItemId, "manager", "Wrong."));
        var after = await kit.Harness.RunAsync(services => services.GetRequiredService<ITimeTrackerService>().AddAsync(
            new TimeEntry { UserId = "ana", UserName = "ana", StageId = work.ItemId, StartUtc = _noon.AddHours(-1), EndUtc = _noon.AddHours(-0.5) }, "manager", "After the lock."));

        // Assert
        Assert.Equal(Kit.LockReason, Assert.Single(add.Errors));
        Assert.Equal(Kit.LockReason, Assert.Single(update.Errors));
        Assert.Equal(Kit.LockReason, Assert.Single(delete.Errors));
        Assert.True(after.Succeeded, string.Join(" ", after.Errors));
    }

    private sealed class Kit : IAsyncDisposable
    {
        public const string LockReason = "The period is submitted.";

        public CalendarTestHarness Harness { get; private set; }

        public TimeEntryDefaults Subject { get; private set; }

        public DateTime? LockedUntilUtc { get; set; }

        public static async Task<Kit> CreateAsync(string defaultWorkRoleId, TimeEntryDefaults subject = null)
        {
            var kit = new Kit { Subject = subject };
            var clock = new Mock<global::OrchardCore.Modules.IClock>();
            var staff = new Mock<IStaffMemberManager>();
            var timeLock = new Mock<ITimeEntryLock>();

            clock.SetupGet(c => c.UtcNow).Returns(_noon);
            staff.Setup(s => s.FindByUserIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((string userId, CancellationToken _) =>
                {
                    if (userId != "ana" || defaultWorkRoleId is null)
                    {
                        return null;
                    }

                    var member = new StaffMember { ItemId = "staff-ana", UserId = "ana", DisplayName = "Ana" };
                    member.Put(new StaffWorkRole { DefaultWorkRoleId = defaultWorkRoleId });

                    return member;
                });
            timeLock.Setup(l => l.FindLockAsync(It.IsAny<string>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((string _, DateTime start, DateTime _, CancellationToken _) => kit.LockedUntilUtc is { } until && start < until ? LockReason : null);

            kit.Harness = await CalendarTestHarness.CreateAsync(
                services =>
                {
                    services.AddTimeTrackerCore();
                    services.AddSingleton(clock.Object);
                    services.AddSingleton(staff.Object);
                    services.AddSingleton(timeLock.Object);
                    services.AddTimeEntryDefaultsProvider<StaffWorkRoleTimeEntryDefaults>();

                    if (subject is not null)
                    {
                        var provider = new Mock<ITimeEntryDefaultsProvider>();

                        provider.SetupGet(p => p.Order).Returns(TimeEntryDefaultsOrder.Subject);
                        provider.Setup(p => p.GetDefaultsAsync(It.IsAny<TimeEntry>(), It.IsAny<CancellationToken>())).ReturnsAsync(() => kit.Subject);
                        services.AddSingleton(provider.Object);
                    }
                },
                TimeTrackerIndexSchema.CreateAsync,
                [new TimeTrackerIndexProvider(), new TimeCategoryIndexProvider(), new TimeStageIndexProvider()],
                [TimeTrackerConstants.CollectionName]);

            return kit;
        }

        public Task<TimeStage> StageAsync(string name)
            => Harness.RunAsync(async services =>
            {
                var manager = services.GetRequiredService<TimeStageManager>();
                var stage = await manager.NewAsync();

                stage.Name = name;
                await manager.CreateAsync(stage);

                return stage;
            });

        public ValueTask DisposeAsync()
            => Harness.DisposeAsync();
    }
}
