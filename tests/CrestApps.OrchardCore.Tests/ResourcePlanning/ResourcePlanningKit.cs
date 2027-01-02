using System.Security.Claims;
using CrestApps.Core;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.BusinessHours.Core;
using CrestApps.OrchardCore.BusinessHours.Models;
using CrestApps.OrchardCore.BusinessHours.Services;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Calendars.Models;
using CrestApps.OrchardCore.ResourcePlanning;
using CrestApps.OrchardCore.ResourcePlanning.Core.Capacity;
using CrestApps.OrchardCore.ResourcePlanning.Core.Indexes;
using CrestApps.OrchardCore.ResourcePlanning.Core.Services;
using CrestApps.OrchardCore.ResourcePlanning.Models;
using CrestApps.OrchardCore.ResourcePlanning.Services;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Workforce.Models;
using CrestApps.OrchardCore.Workforce.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Moq;
using OrchardCore.Entities;
using OrchardCore.Localization;
using OrchardCore.Settings;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Tests.ResourcePlanning;

/// <summary>
/// Resource planning on a real SQLite store: capacity profiles, allocations and the capacity service, with the staff,
/// their published shifts, approved time off and the Business Hours holidays as doubles, and the real calendars for
/// absences. People live in New York unless they say otherwise.
/// </summary>
internal sealed class ResourcePlanningKit : IAsyncDisposable
{
    /// <summary>
    /// The calendar type whose out-of-office events mark absences.
    /// </summary>
    public const string AwayCalendar = "Away";

    public const string Zone = "America/New_York";

    public CalendarTestHarness Harness { get; private set; }

    public Dictionary<string, StaffMember> Staff { get; } = new(StringComparer.Ordinal);

    public ResourcePlanningSettings Settings { get; } = new() { HolidayScheduleId = "holidays" };

    public HoursSchedule Holidays { get; } = new() { TimeZoneId = Zone };

    public List<CalendarEvent> Shifts { get; } = [];

    public List<TimeOffRequest> TimeOff { get; } = [];

    /// <summary>
    /// Gets the Staff scope of each user, by user id; a user not here manages nobody.
    /// </summary>
    public Dictionary<string, StaffScope> StaffScopes { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets the observer that records what the allocation commands told.
    /// </summary>
    public RecordingResourcePlanningObserver Observer { get; } = new();

    public static async Task<ResourcePlanningKit> CreateAsync(Action<IServiceCollection> configure = null, IIndexProvider[] indexProviders = null)
    {
        var kit = new ResourcePlanningKit();

        kit.Harness = await CalendarTestHarness.CreateAsync(
            services =>
            {
                services.AddResourcePlanningCore();
                services.AddScoped<ICatalogEntryHandler<CapacityProfile>, CapacityProfileHandler>();
                services.AddScoped<ICatalogEntryHandler<Allocation>, AllocationHandler>();
                services.AddSingleton<IHttpContextAccessor>(new HttpContextAccessor());
                services.AddCalendarType(AwayCalendar, type => type
                    .WithOwner(CalendarOwnerKind.User)
                    .AddEventType("OutOfOffice", new LocalizationSource("Out of office"), e => e.MarksAbsence()));

                var site = new SiteSettings();

                site.Put(kit.Settings);

                var siteService = new Mock<ISiteService>();

                siteService.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(() =>
                {
                    site.Put(kit.Settings);

                    return site;
                });
                services.RemoveAll<ISiteService>();
                services.AddSingleton(siteService.Object);

                var directory = new Mock<IStaffDirectory>();

                directory.Setup(service => service.GetAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
                    .ReturnsAsync((IEnumerable<string> ids, CancellationToken _) => ids.Where(kit.Staff.ContainsKey).ToDictionary(id => id, id => kit.Staff[id]));
                directory.Setup(service => service.GetNamesAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
                    .ReturnsAsync((IEnumerable<string> ids, CancellationToken _) => ids.Where(kit.Staff.ContainsKey).ToDictionary(id => id, id => kit.Staff[id].DisplayName));
                services.AddSingleton(directory.Object);

                var staff = new Mock<IStaffMemberManager>();

                staff.Setup(service => service.GetByUserIdsAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
                    .ReturnsAsync((IEnumerable<string> userIds, CancellationToken _) => [.. kit.Staff.Values.Where(member => userIds.Contains(member.UserId))]);
                staff.Setup(service => service.FindByUserIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                    .ReturnsAsync((string userId, CancellationToken _) => kit.Staff.Values.FirstOrDefault(member => member.UserId == userId));
                staff.Setup(service => service.SearchAsync(It.IsAny<StaffQuery>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
                    .ReturnsAsync((StaffQuery query, int skip, int take, CancellationToken _) =>
                    {
                        var found = kit.Staff.Values.Where(member => query.Status is null || member.Status == query.Status).OrderBy(member => member.ItemId, StringComparer.Ordinal).ToList();

                        return (found.Count, (IReadOnlyList<StaffMember>)[.. found.Skip(skip).Take(take)]);
                    });
                services.AddSingleton(staff.Object);

                var zones = new Mock<IStaffTimeZoneResolver>();

                zones.Setup(service => service.GetTimeZoneIdAsync(It.IsAny<StaffMember>(), It.IsAny<CancellationToken>()))
                    .ReturnsAsync((StaffMember member, CancellationToken _) => string.IsNullOrEmpty(member?.TimeZoneId) ? Zone : member.TimeZoneId);
                services.AddSingleton(zones.Object);

                var shifts = new Mock<IShiftService>();

                shifts.Setup(service => service.ListWorkerShiftsAsync(It.IsAny<string>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
                    .ReturnsAsync((string workerId, DateTime from, DateTime to, CancellationToken _) =>
                        [.. kit.Shifts.Where(shift => shift.TryGet<ShiftData>(out var data) && data.WorkerId == workerId && shift.StartUtc < to && shift.EndUtc > from)]);
                services.AddSingleton(shifts.Object);

                var requests = new Mock<ITimeOffRequestService>();

                requests.Setup(service => service.PageAsync(It.IsAny<TimeOffRequestQuery>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
                    .ReturnsAsync((TimeOffRequestQuery query, int skip, int take, CancellationToken _) =>
                    {
                        var found = kit.TimeOff.Where(request => request.Status == query.Status && request.EndDate >= query.From && request.StartDate <= query.To).ToList();

                        return (found.Count, (IReadOnlyList<TimeOffRequest>)found);
                    });
                services.AddSingleton(requests.Object);

                var schedules = new Mock<IHoursScheduleSource>();

                schedules.Setup(service => service.FindAsync("holidays", It.IsAny<CancellationToken>())).ReturnsAsync(() => kit.Holidays);
                services.AddSingleton(schedules.Object);
                services.AddOpenHours();

                var scope = new Mock<IStaffScopeService>();

                scope.Setup(service => service.GetScopeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<CancellationToken>()))
                    .ReturnsAsync((ClaimsPrincipal user, CancellationToken _) => kit.StaffScopes.GetValueOrDefault(user?.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty) ?? StaffScope.None);
                services.AddSingleton(scope.Object);
                services.AddSingleton<IResourcePlanningObserver>(kit.Observer);

                services.AddCapacityInputSource<WorkforceShiftCapacitySource>();
                services.AddCapacityInputSource<WorkforceTimeOffCapacitySource>();
                services.AddCapacityInputSource<HolidayCapacitySource>();
                services.AddCapacityInputSource<CalendarAbsenceCapacitySource>();
                configure?.Invoke(services);
            },
            ResourcePlanningIndexSchema.CreateAsync,
            [new CapacityProfileIndexProvider(), new AllocationIndexProvider(), .. indexProviders ?? []],
            [ResourcePlanningConstants.CollectionName]);

        return kit;
    }

    /// <summary>
    /// Adds a person who works for the business.
    /// </summary>
    public StaffMember AddPerson(string id, Action<StaffMember> configure = null)
    {
        var member = new StaffMember { ItemId = id, UserId = "u-" + id, DisplayName = id, TimeZoneId = Zone };

        configure?.Invoke(member);
        Staff[id] = member;

        return member;
    }

    /// <summary>
    /// Publishes a Workforce shift for a person, in New York wall times.
    /// </summary>
    public void AddShift(string staffMemberId, DateTime localStart, DateTime localEnd, int breakMinutes = 0)
    {
        var startUtc = CalendarTime.ToUtc(localStart, Zone);
        var shift = new CalendarEvent
        {
            ItemId = Guid.NewGuid().ToString("n"),
            EventType = "Shift",
            StartUtc = startUtc,
            EndUtc = CalendarTime.ToUtc(localEnd, Zone),
        };
        var segments = new List<ShiftSegment>();

        if (breakMinutes > 0)
        {
            segments.Add(new ShiftSegment { Kind = ActivityKind.Break, StartUtc = startUtc.AddHours(4), EndUtc = startUtc.AddHours(4).AddMinutes(breakMinutes) });
        }

        shift.Put(new ShiftData { WorkerId = staffMemberId, Segments = segments });
        Shifts.Add(shift);
    }

    public Task<T> RunAsync<T>(Func<IServiceProvider, Task<T>> work)
        => Harness.RunAsync(work);

    public Task RunAsync(Func<IServiceProvider, Task> work)
        => Harness.RunAsync(work);

    /// <summary>
    /// A signed-in user with permissions.
    /// </summary>
    public static ClaimsPrincipal User(string userId, params global::OrchardCore.Security.Permissions.Permission[] permissions)
        => CalendarTestHarness.User(userId, [.. permissions.Select(permission => permission.Name)]);

    public ValueTask DisposeAsync()
        => Harness.DisposeAsync();
}

/// <summary>
/// Records what resource planning observers are told.
/// </summary>
internal sealed class RecordingResourcePlanningObserver : IResourcePlanningObserver
{
    public List<string> Events { get; } = [];

    public Task AllocationBookedAsync(Allocation allocation, CancellationToken cancellationToken = default)
        => Add($"booked:{allocation.StaffMemberId}:{allocation.Kind}");

    public Task AllocationChangedAsync(Allocation allocation, Allocation previous, CancellationToken cancellationToken = default)
        => Add($"changed:{previous.Kind}->{allocation.Kind}");

    public Task AllocationReleasedAsync(Allocation allocation, CancellationToken cancellationToken = default)
        => Add($"released:{allocation.ReleaseReason}");

    public Task OverallocationDetectedAsync(string staffMemberId, IReadOnlyList<DateOnly> dates, IReadOnlyList<Allocation> allocations, CancellationToken cancellationToken = default)
        => Add($"over:{staffMemberId}:{string.Join(",", dates.Select(date => date.ToString("MM-dd", System.Globalization.CultureInfo.InvariantCulture)))}");

    private Task Add(string text)
    {
        lock (Events)
        {
            Events.Add(text);
        }

        return Task.CompletedTask;
    }
}