using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.TimeTracker;
using CrestApps.OrchardCore.TimeTracker.Approvals.Payroll;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Moq;
using OrchardCore.Entities;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.TimeTracker;

/// <summary>
/// The pay inputs of approved time: a day off in the period is left to the time off's own pay inputs and the rest of the
/// period is paid, while a period with time a time clock keeps is paid from that clock's timesheets.
/// </summary>
public sealed class TimeApprovalPayInputTests
{
    // Tuesday 1 December 2026, 9:00 in New York.
    private static readonly DateTime _nine = new(2026, 12, 1, 14, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(TimeTrackerConstants.Sources.TimeOff, 6)]
    [InlineData(TimeTrackerConstants.Sources.Kiosk, null)]
    public async Task AWeekWithKeptTime_IsPaidUnlessATimeClockKeepsIt(string source, int? hours)
    {
        // Arrange: Ana logs 6 hours on Tuesday; Wednesday comes from another module.
        var profiles = new Mock<IPayProfileManager>();
        profiles.Setup(manager => manager.ListByStaffMemberAsync(TimeApprovalKit.StaffMemberId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([new EmployeePayProfile { ItemId = "profile-ana", StaffMemberId = TimeApprovalKit.StaffMemberId }]);

        var site = new SiteSettings();
        site.Put(new TimeApprovalSettings { PayCodeId = "regular" });
        var siteService = new Mock<ISiteService>();
        siteService.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(site);

        await using var kit = await TimeApprovalKit.CreateAsync(configure: services =>
        {
            services.AddSingleton(profiles.Object);
            services.Replace(ServiceDescriptor.Singleton(siteService.Object));
            services.AddScoped<TimeApprovalPayInputSource>();
        });
        await kit.AddAsync("e1", _nine, 360);
        await kit.Harness.RunAsync(services => services.GetRequiredService<ITimeTrackerService>().SyncAsync(new TimeEntrySync
        {
            UserId = TimeApprovalKit.UserId,
            UserName = "Ana",
            ManagedBy = "clock",
            Source = source,
            FromUtc = _nine.AddDays(1).AddHours(-9),
            ToUtc = _nine.AddDays(1).AddHours(15),
            BuildAsync = _ => Task.FromResult<IReadOnlyList<TimeEntry>>([new TimeEntry { UserId = TimeApprovalKit.UserId, StageId = kit.Internal.ItemId, StartUtc = _nine.AddDays(1), EndUtc = _nine.AddDays(1).AddHours(8) }]),
        }));
        var submitted = await kit.SubmitAsync(new DateOnly(2026, 12, 1));
        await kit.ApproveAsync(submitted.Approval.ItemId);

        // Act
        var inputs = await kit.Harness.RunAsync(services => services.GetRequiredService<TimeApprovalPayInputSource>().GetInputsAsync(new PayInputQuery()), commit: false);

        // Assert
        Assert.Equal(2, (await kit.EntriesAsync()).Count);
        Assert.Equal(hours is null ? [] : [((DateOnly?)new DateOnly(2026, 12, 1), (decimal)hours)], inputs.Select(input => ((DateOnly?)input.Date, input.Hours)));
    }
}
