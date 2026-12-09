using System.Security.Claims;
using System.Text.Json;
using CrestApps.Core;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Calendars.AI;
using CrestApps.OrchardCore.Calendars.Core.External;
using CrestApps.OrchardCore.Calendars.Core.Services;
using CrestApps.OrchardCore.Calendars.Core.ICalendar;
using CrestApps.OrchardCore.Calendars.Models;
using CrestApps.OrchardCore.Calendars.Services;
using CrestApps.OrchardCore.Tests.Agent.Media;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Localization;
using OrchardCore.Media;

namespace CrestApps.OrchardCore.Tests.Calendars;

/// <summary>
/// The .ics and outside calendar tools ask what the calendar's pages ask: reading the calendar to export it, adding events
/// to import a file from the media library the caller may use, and managing it to connect, disconnect or sync it. The
/// subscription address is never returned.
/// </summary>
public sealed class CalendarFileAndSubscriptionAIToolTests
{
    private const string Ics = "BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//Test//EN\r\nBEGIN:VEVENT\r\nUID:thanksgiving-2026@example.com\r\nDTSTART;VALUE=DATE:20261126\r\nDTEND;VALUE=DATE:20261127\r\nSUMMARY:Thanksgiving\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n";

    private static readonly string _access = CalendarPermissions.AccessCalendars.Name;
    private static readonly string _manageAll = CalendarPermissions.ManageAllCalendars.Name;

    [Fact]
    public async Task ExportCalendar_IsForSomeoneWhoCanSeeTheCalendar()
    {
        // Arrange
        await using var harness = await CreateAsync(new InMemoryMediaFileStore());
        var calendar = await harness.CreateCalendarAsync(CalendarTestHarness.General, "Company holidays", c =>
            c.Shares.Add(new CalendarShare { PrincipalKind = CalendarPrincipalKind.User, PrincipalId = "jane", Access = CalendarAccessLevel.Read }));

        // Act
        var stranger = await InvokeAsync(harness, CalendarTestHarness.User("john", _access), new ExportCalendarTool(), new() { ["calendarId"] = calendar.ItemId });
        var jane = Parse(await InvokeAsync(harness, CalendarTestHarness.User("jane", _access), new ExportCalendarTool(), new() { ["calendarId"] = calendar.ItemId }));

        // Assert
        Assert.Equal(CalendarToolSupport.CalendarNotFound, stranger);
        Assert.Equal(calendar.ItemId, jane.GetProperty("calendarId").GetString());
        Assert.Equal("Company holidays", jane.GetProperty("calendar").GetString());
        Assert.False(string.IsNullOrEmpty(jane.GetProperty("note").GetString()));
    }

    [Fact]
    public async Task ImportCalendarEvents_AddsTheFilesEvents_AndUpdatesThemOnASecondImport()
    {
        // Arrange
        var media = new InMemoryMediaFileStore().AddFile("calendars/holidays.ics", Ics);
        await using var harness = await CreateAsync(media);
        var calendar = await harness.CreateCalendarAsync(CalendarTestHarness.General, "Company holidays");
        var admin = Admin();
        var arguments = new Dictionary<string, object> { ["calendarId"] = calendar.ItemId, ["mediaPath"] = "calendars/holidays.ics" };

        // Act
        var first = Parse(await InvokeAsync(harness, admin, new ImportCalendarEventsTool(), arguments));
        var second = Parse(await InvokeAsync(harness, admin, new ImportCalendarEventsTool(), arguments));
        var events = await harness.RunAsync(services => services.GetRequiredService<ICalendarEventStore>().ListByCalendarAsync(calendar.ItemId, 0, 10), commit: false);

        // Assert
        Assert.Equal(1, first.GetProperty("added").GetInt32());
        Assert.Equal(0, second.GetProperty("added").GetInt32());
        Assert.Equal(1, second.GetProperty("changed").GetInt32() + second.GetProperty("unchanged").GetInt32());
        Assert.Equal("Thanksgiving", Assert.Single(events).Title);
    }

    [Fact]
    public async Task ImportCalendarEvents_RefusesAReaderAFileThatIsNotIcsAndAMissingFile_AndAddsNothing()
    {
        // Arrange
        var media = new InMemoryMediaFileStore()
            .AddFile("calendars/holidays.ics", Ics)
            .AddFile("calendars/holidays.csv", "a,b");
        await using var harness = await CreateAsync(media);
        var calendar = await harness.CreateCalendarAsync(CalendarTestHarness.General, "Company holidays", c =>
            c.Shares.Add(new CalendarShare { PrincipalKind = CalendarPrincipalKind.User, PrincipalId = "jane", Access = CalendarAccessLevel.Read }));
        var jane = CalendarTestHarness.User("jane", _access, MediaPermissions.ManageMedia.Name, MediaPermissions.ManageMediaFolder.Name);
        var noMedia = CalendarTestHarness.User("admin", _manageAll);

        // Act
        var reader = await InvokeAsync(harness, jane, new ImportCalendarEventsTool(), new() { ["calendarId"] = calendar.ItemId, ["mediaPath"] = "calendars/holidays.ics" });
        var csv = await InvokeAsync(harness, Admin(), new ImportCalendarEventsTool(), new() { ["calendarId"] = calendar.ItemId, ["mediaPath"] = "calendars/holidays.csv" });
        var missing = await InvokeAsync(harness, Admin(), new ImportCalendarEventsTool(), new() { ["calendarId"] = calendar.ItemId, ["mediaPath"] = "calendars/none.ics" });
        var outside = await InvokeAsync(harness, Admin(), new ImportCalendarEventsTool(), new() { ["calendarId"] = calendar.ItemId, ["mediaPath"] = "../secrets.ics" });
        var notAllowed = await InvokeAsync(harness, noMedia, new ImportCalendarEventsTool(), new() { ["calendarId"] = calendar.ItemId, ["mediaPath"] = "calendars/holidays.ics" });
        var events = await harness.RunAsync(services => services.GetRequiredService<ICalendarEventStore>().ListByCalendarAsync(calendar.ItemId, 0, 10), commit: false);

        // Assert
        Assert.StartsWith("Nothing was imported: only someone who can add events", Assert.IsType<string>(reader), StringComparison.Ordinal);
        Assert.Equal("Nothing was imported: 'calendars/holidays.csv' is not an .ics file.", csv);
        Assert.Equal("Nothing was imported: there is no media file at 'calendars/none.ics'.", missing);
        Assert.StartsWith("Nothing was imported: '../secrets.ics' is not a media path.", Assert.IsType<string>(outside), StringComparison.Ordinal);
        Assert.StartsWith("Nothing was imported: the user isn't allowed to use the media file", Assert.IsType<string>(notAllowed), StringComparison.Ordinal);
        Assert.Empty(events);
    }

    [Fact]
    public async Task SetCalendarSubscription_ConnectsAndDisconnects_AndNeverReturnsTheAddress()
    {
        // Arrange
        await using var harness = await CreateAsync(new InMemoryMediaFileStore());
        var calendar = await harness.CreateCalendarAsync(CalendarTestHarness.General, "Holidays");
        const string address = "https://calendars.example.com/private/abc123secret/basic.ics";

        // Act
        var connected = await InvokeAsync(harness, Admin(), new SetCalendarSubscriptionTool(), new()
        {
            ["calendarId"] = calendar.ItemId,
            ["url"] = address,
            ["intervalMinutes"] = 30,
        });
        var stored = Subscription(await FindCalendarAsync(harness, calendar.ItemId));
        var slower = Parse(await InvokeAsync(harness, Admin(), new SetCalendarSubscriptionTool(), new() { ["calendarId"] = calendar.ItemId, ["intervalMinutes"] = 120 }));
        var keptAddress = Subscription(await FindCalendarAsync(harness, calendar.ItemId));
        var disconnected = Parse(await InvokeAsync(harness, Admin(), new SetCalendarSubscriptionTool(), new() { ["calendarId"] = calendar.ItemId, ["action"] = "disconnect" }));
        var after = Subscription(await FindCalendarAsync(harness, calendar.ItemId));

        // Assert
        Assert.DoesNotContain("abc123secret", Assert.IsType<string>(connected), StringComparison.Ordinal);
        Assert.True(Parse(connected).GetProperty("subscription").GetProperty("hasAddress").GetBoolean());
        Assert.Equal(address, stored.Url);
        Assert.Equal(30, stored.IntervalMinutes);
        Assert.True(stored.Enabled);
        Assert.Equal(120, slower.GetProperty("subscription").GetProperty("intervalMinutes").GetInt32());
        Assert.Equal(address, keptAddress.Url);
        Assert.False(disconnected.GetProperty("subscription").GetProperty("hasAddress").GetBoolean());
        Assert.Null(after.Url);
        Assert.False(after.Enabled);
    }

    [Fact]
    public async Task SetCalendarSubscription_RefusesANonManagerABadAddressAndAnUnknownProvider_AndChangesNothing()
    {
        // Arrange
        await using var harness = await CreateAsync(new InMemoryMediaFileStore());
        var calendar = await harness.CreateCalendarAsync(CalendarTestHarness.General, "Holidays", c =>
            c.Shares.Add(new CalendarShare { PrincipalKind = CalendarPrincipalKind.User, PrincipalId = "jane", Access = CalendarAccessLevel.Write }));

        // Act
        var writer = await InvokeAsync(harness, CalendarTestHarness.User("jane", _access), new SetCalendarSubscriptionTool(), new() { ["calendarId"] = calendar.ItemId, ["url"] = "https://example.com/a.ics" });
        var badScheme = await InvokeAsync(harness, Admin(), new SetCalendarSubscriptionTool(), new() { ["calendarId"] = calendar.ItemId, ["url"] = "ftp://example.com/a.ics" });
        var noAddress = await InvokeAsync(harness, Admin(), new SetCalendarSubscriptionTool(), new() { ["calendarId"] = calendar.ItemId });
        var unknown = await InvokeAsync(harness, Admin(), new SetCalendarSubscriptionTool(), new() { ["calendarId"] = calendar.ItemId, ["provider"] = "nope", ["url"] = "https://example.com/a.ics" });
        var stored = await FindCalendarAsync(harness, calendar.ItemId);

        // Assert
        Assert.Equal("Nothing was changed: only someone who manages the calendar can change its subscription.", writer);
        Assert.Equal("Nothing was changed: the address must start with https://, http:// or webcal://.", badScheme);
        Assert.StartsWith("Nothing was changed: give the outside calendar's public address", Assert.IsType<string>(noAddress), StringComparison.Ordinal);
        Assert.StartsWith("Nothing was changed: the provider 'nope' is not available.", Assert.IsType<string>(unknown), StringComparison.Ordinal);
        Assert.Null(Subscription(stored));
    }

    [Fact]
    public async Task SyncCalendarSubscription_SyncsAConnectedCalendar_AndRefusesOneThatIsNotConnected()
    {
        // Arrange
        await using var harness = await CreateAsync(new InMemoryMediaFileStore());
        var calendar = await harness.CreateCalendarAsync(CalendarTestHarness.General, "Holidays");
        var other = await harness.CreateCalendarAsync(CalendarTestHarness.General, "Projects");

        await InvokeAsync(harness, Admin(), new SetCalendarSubscriptionTool(), new() { ["calendarId"] = calendar.ItemId, ["url"] = "https://example.com/a.ics" });

        // Act
        var synced = Parse(await InvokeAsync(harness, Admin(), new SyncCalendarSubscriptionTool(), new() { ["calendarId"] = calendar.ItemId }));
        var notConnected = await InvokeAsync(harness, Admin(), new SyncCalendarSubscriptionTool(), new() { ["calendarId"] = other.ItemId });
        var stored = Subscription(await FindCalendarAsync(harness, calendar.ItemId));

        // Assert
        Assert.True(synced.GetProperty("synced").GetBoolean());
        Assert.Equal(0, synced.GetProperty("added").GetInt32());
        Assert.StartsWith("Nothing was synced: the calendar isn't connected", Assert.IsType<string>(notConnected), StringComparison.Ordinal);
        Assert.NotNull(stored.LastSyncedUtc);
    }

    private static CalendarSubscription Subscription(Calendar calendar)
        => calendar.TryGet<CalendarSubscription>(out var subscription) ? subscription : null;

    private static ClaimsPrincipal Admin()
        => CalendarTestHarness.User("admin", _manageAll, MediaPermissions.ManageMedia.Name, MediaPermissions.ManageMediaFolder.Name);

    private static JsonElement Parse(object result)
    {
        var text = Assert.IsType<string>(result);

        Assert.StartsWith("{", text, StringComparison.Ordinal);

        return JsonElement.Parse(text);
    }

    private static Task<CalendarTestHarness> CreateAsync(InMemoryMediaFileStore media)
    {
        return CalendarTestHarness.CreateAsync(services =>
        {
            services.AddCalendarProvider<FakeIcsProvider>();
            services.AddSingleton<IMediaFileStore>(media);
            services.AddSingleton<TestHttpContextAccessor>();
            services.AddSingleton<IHttpContextAccessor>(provider => provider.GetRequiredService<TestHttpContextAccessor>());
        });
    }

    private static Task<object> InvokeAsync(CalendarTestHarness harness, ClaimsPrincipal user, AIFunction tool, Dictionary<string, object> arguments)
    {
        return harness.RunAsync(async services =>
        {
            services.GetRequiredService<TestHttpContextAccessor>().HttpContext = new DefaultHttpContext { User = user, RequestServices = services };

            return await tool.InvokeAsync(new AIFunctionArguments(arguments) { Services = services }, TestContext.Current.CancellationToken);
        });
    }

    private static Task<Calendar> FindCalendarAsync(CalendarTestHarness harness, string id)
    {
        return harness.RunAsync(services => services.GetRequiredService<ICalendarService>().FindByIdAsync(id).AsTask(), commit: false);
    }

    private sealed class TestHttpContextAccessor : IHttpContextAccessor
    {
        public HttpContext HttpContext { get; set; }
    }

    private sealed class FakeIcsProvider : ICalendarProvider
    {
        public string Name => "ics";

        public LocalizationSource DisplayName { get; } = new("iCalendar address");

        public Task<IReadOnlyList<ICalendarEventData>> PullAsync(Calendar calendar, CalendarSubscription subscription, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<ICalendarEventData>>([]);
    }
}
