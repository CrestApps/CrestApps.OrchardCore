using System.Security.Claims;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Workforce;
using CrestApps.OrchardCore.Workforce.Models;
using CrestApps.OrchardCore.Workforce.Services;
using Moq;

namespace CrestApps.OrchardCore.Tests.Workforce;

/// <summary>
/// The time clock's punches for Time Tracker's <c>clockMyTime</c>: no permission is checked, the signed-in person must be
/// a worker, then the time clock's own rules apply.
/// </summary>
public sealed class WorkforceTimeClockSelfPunchTests
{
    [Fact]
    public async Task Punch_RecordsAPunchForTheCallersOwnWorker()
    {
        var timeClock = new Mock<ITimeClockService>();
        var worker = new StaffMember { ItemId = "w1", UserId = "ana" };

        timeClock.Setup(clock => clock.PunchAsync(It.IsAny<TimePunchRequest>(), "ana", It.IsAny<CancellationToken>()))
            .ReturnsAsync((TimePunchRequest request, string _, CancellationToken _) => new PlanningResult<TimePunch> { Value = new TimePunch { WorkerId = request.WorkerId, Kind = request.Kind, Utc = CalendarTestHarness.Now } });
        timeClock.Setup(clock => clock.GetStatusAsync(worker, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TimeClockStatus { TimeZoneId = "America/Chicago" });

        var punches = Create(timeClock.Object, worker);

        // The caller holds none of the My Work permissions: the tool checks none.
        var result = await punches.PunchAsync(User(), "breakstart", TestContext.Current.CancellationToken);

        Assert.True(result.Succeeded);
        Assert.Equal("BreakStart", result.Punch);
        Assert.Equal("America/Chicago", result.TimeZoneId);
        timeClock.Verify(clock => clock.PunchAsync(It.Is<TimePunchRequest>(request => request.WorkerId == "w1" && request.Kind == TimePunchKind.BreakStart && request.Source == TimePunchSource.Web), "ana", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Punch_IsRefusedForAnUnknownPunch_ANonWorker_AndNobodySignedIn()
    {
        var timeClock = new Mock<ITimeClockService>();
        var worker = new StaffMember { ItemId = "w1", UserId = "ana" };

        var unknown = await Create(timeClock.Object, worker).PunchAsync(User(), "2", TestContext.Current.CancellationToken);
        var state = await Create(timeClock.Object, null).GetStateAsync(User(), TestContext.Current.CancellationToken);
        var anonymous = await Create(timeClock.Object, worker).PunchAsync(new ClaimsPrincipal(new ClaimsIdentity()), "In", TestContext.Current.CancellationToken);

        Assert.Equal("Sign in to punch.", Assert.Single(anonymous.Errors));
        Assert.StartsWith("Choose a punch:", Assert.Single(unknown.Errors), StringComparison.Ordinal);
        Assert.Equal("You aren't a worker, so you have no time clock to punch.", state.Refusal);
        timeClock.Verify(clock => clock.PunchAsync(It.IsAny<TimePunchRequest>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private static TimeClockSelfPunch Create(ITimeClockService timeClock, StaffMember worker)
    {
        var workers = new Mock<IStaffMemberManager>();

        workers.Setup(manager => manager.FindByUserIdAsync("ana", It.IsAny<CancellationToken>())).ReturnsAsync(worker);

        return new TimeClockSelfPunch(workers.Object, timeClock, new PassThroughStringLocalizer<TimeClockSelfPunch>());
    }

    private static ClaimsPrincipal User()
        => CalendarTestHarness.User("ana");
}
