using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using CrestApps.Core.AI.Agents;
using CrestApps.Core.Security;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Scheduling;
using CrestApps.OrchardCore.Scheduling.AI;
using CrestApps.OrchardCore.Scheduling.Models;
using CrestApps.OrchardCore.Scheduling.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using static CrestApps.OrchardCore.Tests.Scheduling.SchedulingTestSupport;
using CalendarsAgentStartup = CrestApps.OrchardCore.Calendars.AIAgentStartup;
using SchedulingAgentStartup = CrestApps.OrchardCore.Scheduling.AIAgentStartup;

namespace CrestApps.OrchardCore.Tests.Scheduling;

/// <summary>
/// The Appointments Agent carries the appointment tools the Calendar Agent gave up, plus booking and changing an
/// appointment for the staff. Someone who may manage appointments books without getting the customer's manage code and
/// moves or cancels without proof; a visitor still needs proof and gets the code.
/// </summary>
public sealed class AppointmentsAgentTests
{
    private static readonly string[] _appointmentTools =
    [
        "listAppointmentTypes",
        "findAppointmentSlots",
        "listAppointments",
        "getAppointment",
        "bookAppointment",
        "changeAppointment",
        "setAppointmentStatus",
        "listAppointmentWaitlist",
        "addToAppointmentWaitlist",
        "removeFromAppointmentWaitlist",
    ];

    [Fact]
    public void AppointmentsAgent_CarriesTheTenAppointmentTools_AndTheCalendarAgentNoLonger()
    {
        // Act
        var scheduling = GetAgents(typeof(SchedulingAgentStartup));
        var calendars = GetAgents(typeof(CalendarsAgentStartup));
        var appointments = scheduling[SchedulingAgentStartup.AppointmentsAgentName];
        var calendar = calendars[CalendarsAgentStartup.CalendarAgentName];

        // Assert
        Assert.Equal(_appointmentTools.Order(StringComparer.Ordinal), appointments.ToolNames.Order(StringComparer.Ordinal));
        Assert.Equal("Appointments Agent", appointments.DisplayText);
        Assert.False(string.IsNullOrWhiteSpace(appointments.Description));
        Assert.Contains("bookAppointment", appointments.Instructions, StringComparison.Ordinal);
        Assert.Empty(calendar.ToolNames.Intersect(_appointmentTools.Where(name => name is not "listAppointmentTypes"), StringComparer.Ordinal));
        Assert.DoesNotContain("listAppointmentTypes", calendar.ToolNames);
        Assert.Contains("Appointments Agent", calendar.Description, StringComparison.Ordinal);
        Assert.Contains("exportCalendar", calendar.ToolNames);
        Assert.Contains("importCalendarEvents", calendar.ToolNames);
        Assert.Equal(14, calendar.ToolNames.Count);
    }

    [Fact]
    public void VisitorHelpAgent_NamesTheBookingCourseAndCredentialTools_WithinTwentyTools()
    {
        // Act
        var visitor = GetAgents(typeof(SchedulingAgentStartup))[SchedulingAgentStartup.AgentName];

        // Assert
        Assert.Contains("findBookingAvailability", visitor.ToolNames);
        Assert.Contains("searchCourseCatalog", visitor.ToolNames);
        Assert.Contains("verifyCredential", visitor.ToolNames);
        Assert.True(visitor.ToolNames.Count <= 20);
        Assert.Contains("verifyCredential", visitor.Instructions, StringComparison.Ordinal);
    }

    [Fact]
    public void ChangeAppointment_NoLongerRequiresProofInItsSchema()
    {
        // Act
        var required = new ChangeAppointmentTool().JsonSchema.GetProperty("required").EnumerateArray().Select(item => item.GetString()).ToList();

        // Assert
        Assert.DoesNotContain("proof", required);
        Assert.Contains("appointmentId", required);
        Assert.Contains("action", required);
    }

    [Fact]
    public async Task BookAppointment_ForAManager_ReturnsNoManageCode_ButAVisitorGetsIt()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var resource = await AddResourceAsync(harness, "Dr. Lee");
        var type = await AddTypeAsync(harness, [resource.ItemId], t => t.AllowSelfService = true);
        var manager = CalendarTestHarness.User("admin", SchedulingPermissions.ManageAppointments.Name);
        var visitor = new ClaimsPrincipal(new ClaimsIdentity());

        // Act
        var byManager = Parse(await InvokeAsync(harness, manager, new BookAppointmentTool(), new()
        {
            ["appointmentTypeId"] = type.ItemId,
            ["startUtc"] = Iso(Utc(Day.AddHours(10))),
            ["customerName"] = "Maria Lopez",
            ["customerEmail"] = "maria@contoso.com",
        }));
        var byVisitor = Parse(await InvokeAsync(harness, visitor, new BookAppointmentTool(), new()
        {
            ["appointmentTypeId"] = type.ItemId,
            ["startUtc"] = Iso(Utc(Day.AddHours(14))),
            ["customerName"] = "John Reed",
            ["customerEmail"] = "john@contoso.com",
        }));
        var stored = await FindAppointmentAsync(harness, byManager.GetProperty("appointmentId").GetString());

        // Assert
        Assert.False(byManager.TryGetProperty("manageCode", out _));
        Assert.False(string.IsNullOrEmpty(stored.ManageToken));
        Assert.DoesNotContain(stored.ManageToken, byManager.GetRawText(), StringComparison.Ordinal);
        Assert.False(string.IsNullOrEmpty(byVisitor.GetProperty("manageCode").GetString()));
        Assert.Equal("2026-11-03T10:00-05:00", byManager.GetProperty("start").GetString());
    }

    [Fact]
    public async Task ChangeAppointment_AManagerCancelsWithoutProof_ButAVisitorWithoutProofChangesNothing()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var resource = await AddResourceAsync(harness, "Dr. Lee");
        var type = await AddTypeAsync(harness, [resource.ItemId], t => t.AllowSelfService = true);
        var booked = await BookAsync(harness, Request(type, Day.AddHours(10), "Maria Lopez", "maria@contoso.com"));
        var manager = CalendarTestHarness.User("admin", SchedulingPermissions.ManageAppointments.Name);
        var visitor = new ClaimsPrincipal(new ClaimsIdentity());
        var arguments = new Dictionary<string, object> { ["appointmentId"] = booked.Appointment.ItemId, ["action"] = "cancel" };

        // Act
        var refused = await InvokeAsync(harness, visitor, new ChangeAppointmentTool(), arguments);
        var stillBooked = await FindAppointmentAsync(harness, booked.Appointment.ItemId);
        var cancelled = await InvokeAsync(harness, manager, new ChangeAppointmentTool(), arguments);
        var stored = await FindAppointmentAsync(harness, booked.Appointment.ItemId);

        // Assert
        Assert.True(booked.Succeeded);
        Assert.Equal("No appointment matches that id and proof.", refused);
        Assert.NotEqual(AppointmentStatus.Cancelled, stillBooked.Status);
        Assert.Equal("Done.", cancelled);
        Assert.Equal(AppointmentStatus.Cancelled, stored.Status);
    }

    [Fact]
    public async Task ChangeAppointment_AVisitorWithTheEmailOnTheAppointment_CanStillCancel()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var resource = await AddResourceAsync(harness, "Dr. Lee");
        var type = await AddTypeAsync(harness, [resource.ItemId], t => t.AllowSelfService = true);
        var booked = await BookAsync(harness, Request(type, Day.AddHours(10), "Maria Lopez", "maria@contoso.com"));

        // Act
        var result = await InvokeAsync(harness, new ClaimsPrincipal(new ClaimsIdentity()), new ChangeAppointmentTool(), new()
        {
            ["appointmentId"] = booked.Appointment.ItemId,
            ["proof"] = "MARIA@contoso.com",
            ["action"] = "cancel",
        });
        var stored = await FindAppointmentAsync(harness, booked.Appointment.ItemId);

        // Assert
        Assert.Equal("Done.", result);
        Assert.Equal(AppointmentStatus.Cancelled, stored.Status);
    }

    private static string Iso(DateTime utc)
        => DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    private static Task<CalendarTestHarness> CreateAsync()
    {
        return SchedulingTestSupport.CreateAsync(services =>
        {
            services.AddScoped<SchedulingResourceCalendars>();
            services.AddCalendarType(SchedulingConstants.CalendarType, type => type.ManagedByCode());
            services.AddSingleton<TestHttpContextAccessor>();
            services.AddSingleton<IHttpContextAccessor>(provider => provider.GetRequiredService<TestHttpContextAccessor>());
            services.AddScoped<TestUserAccessor>();
            services.AddScoped<IUserAccessor>(provider => provider.GetRequiredService<TestUserAccessor>());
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

    private static Task<Appointment> FindAppointmentAsync(CalendarTestHarness harness, string id)
    {
        return harness.RunAsync(services => services.GetRequiredService<IAppointmentService>().FindByIdAsync(id), commit: false);
    }

    private static JsonElement Parse(object result)
    {
        var text = Assert.IsType<string>(result);

        Assert.StartsWith("{", text, StringComparison.Ordinal);

        return JsonElement.Parse(text);
    }

    private static IReadOnlyDictionary<string, AIAgentDefinition> GetAgents(Type startupType)
    {
        var services = new ServiceCollection();
        var localizer = Activator.CreateInstance(typeof(PassThroughLocalizer<>).MakeGenericType(startupType));
        var startup = (global::OrchardCore.Modules.StartupBase)Activator.CreateInstance(startupType, localizer);

        startup.ConfigureServices(services);

        using var provider = services.BuildServiceProvider();

        return provider.GetRequiredService<IOptions<AIAgentOptions>>().Value.Agents;
    }

    private sealed class TestHttpContextAccessor : IHttpContextAccessor
    {
        public HttpContext HttpContext { get; set; }
    }

    private sealed class TestUserAccessor : IUserAccessor
    {
        public ClaimsPrincipal User { get; set; }
    }

    private sealed class PassThroughLocalizer<T> : IStringLocalizer<T>
    {
        public LocalizedString this[string name]
            => new(name, name);

        public LocalizedString this[string name, params object[] arguments]
            => new(name, string.Format(CultureInfo.InvariantCulture, name, arguments));

        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures)
            => [];
    }
}
