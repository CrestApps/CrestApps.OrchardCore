using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using CrestApps.Core.Security;
using CrestApps.OrchardCore.Scheduling;
using CrestApps.OrchardCore.Scheduling.AI;
using CrestApps.OrchardCore.Scheduling.Models;
using CrestApps.OrchardCore.Scheduling.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using static CrestApps.OrchardCore.Tests.Scheduling.SchedulingTestSupport;

namespace CrestApps.OrchardCore.Tests.Scheduling;

/// <summary>
/// The customer booking tools do what the public booking pages allow for anyone who does not manage appointments: only
/// the types customers may book themselves, the per-customer limit, and a change only with the manage code inside the
/// type's notice. Staff with <see cref="SchedulingPermissions.ManageAppointments"/> keep the admin behavior.
/// </summary>
public sealed class SchedulingCustomerAIToolTests
{
    private static readonly ClaimsPrincipal _visitor = new(new ClaimsIdentity());
    private static readonly ClaimsPrincipal _staff = CalendarTestHarness.User("staff", SchedulingPermissions.ManageAppointments.Name);

    [Fact]
    public async Task ListAppointmentTypes_ForACustomer_ListsOnlyTheTypesCustomersMayBook()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var resource = await AddResourceAsync(harness, "Dr. Lee");
        await AddTypeAsync(harness, [resource.ItemId], type => { type.Name = "Online"; type.AllowSelfService = true; });
        await AddTypeAsync(harness, [resource.ItemId], type => { type.Name = "Internal"; type.AllowSelfService = false; });

        // Act
        var customer = Names(await InvokeAsync(harness, _visitor, new ListAppointmentTypesTool(), []));
        var staff = Names(await InvokeAsync(harness, _staff, new ListAppointmentTypesTool(), []));

        // Assert
        Assert.Equal(["Online"], customer);
        Assert.Equal(["Internal", "Online"], staff.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task BookAppointment_ForACustomer_RefusesATypeCustomersMayNotBook()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var resource = await AddResourceAsync(harness, "Dr. Lee");
        var type = await AddTypeAsync(harness, [resource.ItemId], type => type.AllowSelfService = false);
        var arguments = Booking(type, Day.AddHours(10));

        // Act
        var customer = await InvokeAsync(harness, _visitor, new BookAppointmentTool(), arguments);
        var staff = await InvokeAsync(harness, _staff, new BookAppointmentTool(), Booking(type, Day.AddHours(11)));

        // Assert
        Assert.StartsWith("Give a bookable appointmentTypeId", Assert.IsType<string>(customer), StringComparison.Ordinal);
        Assert.StartsWith("{", Assert.IsType<string>(staff), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ListAppointmentTypes_ForAVisitorTheChannelPublished_IgnoresTheStaffRequestThatStartedTheTurn()
    {
        // Arrange: a phone or SMS channel publishes the customer as a visitor while a staff member's request runs the turn.
        await using var harness = await CreateAsync();
        var resource = await AddResourceAsync(harness, "Dr. Lee");
        await AddTypeAsync(harness, [resource.ItemId], type => { type.Name = "Online"; type.AllowSelfService = true; });
        await AddTypeAsync(harness, [resource.ItemId], type => { type.Name = "Internal"; type.AllowSelfService = false; });

        // Act
        var customer = Names(await InvokeAsync(harness, _visitor, new ListAppointmentTypesTool(), [], requestUser: _staff));

        // Assert
        Assert.Equal(["Online"], customer);
    }

    [Fact]
    public async Task BookAppointment_ForACustomer_KeepsToTheLimitOfUpcomingAppointments()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var resource = await AddResourceAsync(harness, "Dr. Lee");
        var type = await AddTypeAsync(harness, [resource.ItemId], type => { type.AllowSelfService = true; type.MaxUpcomingPerCustomer = 1; });

        // Act
        var first = await InvokeAsync(harness, _visitor, new BookAppointmentTool(), Booking(type, Day.AddHours(10)));
        var second = await InvokeAsync(harness, _visitor, new BookAppointmentTool(), Booking(type, Day.AddHours(11)));

        // Assert
        Assert.StartsWith("{", Assert.IsType<string>(first), StringComparison.Ordinal);
        Assert.StartsWith("Not booked:", Assert.IsType<string>(second), StringComparison.Ordinal);
    }

    [Fact]
    public async Task BookAppointment_ForACustomer_NeedsAnEmailAddress_AsThePublicPageDoes()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var resource = await AddResourceAsync(harness, "Dr. Lee");
        var type = await AddTypeAsync(harness, [resource.ItemId], type => type.AllowSelfService = true);
        var phoneOnly = Booking(type, Day.AddHours(10));
        phoneOnly.Remove("customerEmail");
        phoneOnly["customerPhone"] = "+17025550100";

        // Act
        var customer = await InvokeAsync(harness, _visitor, new BookAppointmentTool(), phoneOnly);
        var staff = await InvokeAsync(harness, _staff, new BookAppointmentTool(), phoneOnly);

        // Assert
        Assert.Equal("Not booked: Your email address is required.", customer);
        Assert.StartsWith("{", Assert.IsType<string>(staff), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ChangeAppointment_ForACustomer_NeedsTheManageCode()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var resource = await AddResourceAsync(harness, "Dr. Lee");
        var type = await AddTypeAsync(harness, [resource.ItemId], type => type.AllowSelfService = true);
        var booked = await BookAsync(harness, Request(type, Day.AddHours(10)));

        // Act: an email address is not a secret, so it proves nothing for a customer.
        var customer = await InvokeAsync(harness, _visitor, new ChangeAppointmentTool(), Change(booked.Appointment.ItemId, "john@contoso.com"));
        var staff = await InvokeAsync(harness, _staff, new ChangeAppointmentTool(), Change(booked.Appointment.ItemId, "john@contoso.com"));

        // Assert
        Assert.Equal("No appointment matches that id and proof.", customer);
        Assert.Equal("Done.", staff);
    }

    [Fact]
    public async Task ChangeAppointment_ForACustomer_KeepsToTheCancelNotice()
    {
        // Arrange: the appointment is inside the type's cancel notice.
        await using var harness = await CreateAsync();
        var resource = await AddResourceAsync(harness, "Dr. Lee");
        var type = await AddTypeAsync(harness, [resource.ItemId], type => { type.AllowSelfService = true; type.CancelNoticeMinutes = 60 * 24 * 365 * 5; });
        var booked = await BookAsync(harness, Request(type, Day.AddHours(10)));

        // Act
        var customer = await InvokeAsync(harness, _visitor, new ChangeAppointmentTool(), Change(booked.Appointment.ItemId, booked.Appointment.ManageToken));
        var stored = await harness.RunAsync(services => services.GetRequiredService<IAppointmentService>().FindByIdAsync(booked.Appointment.ItemId), commit: false);

        // Assert
        Assert.StartsWith("Not changed:", Assert.IsType<string>(customer), StringComparison.Ordinal);
        Assert.NotEqual(AppointmentStatus.Cancelled, stored.Status);
    }

    private static Dictionary<string, object> Booking(AppointmentType type, DateTime startLocal)
        => new()
        {
            ["appointmentTypeId"] = type.ItemId,
            ["startUtc"] = Utc(startLocal).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture),
            ["customerName"] = "John Smith",
            ["customerEmail"] = "john@contoso.com",
        };

    private static Dictionary<string, object> Change(string appointmentId, string proof)
        => new()
        {
            ["appointmentId"] = appointmentId,
            ["proof"] = proof,
            ["action"] = "cancel",
        };

    private static List<string> Names(object result)
        => JsonElement.Parse(Assert.IsType<string>(result)).EnumerateArray().Select(item => item.GetProperty("name").GetString()).ToList();

    private static Task<CalendarTestHarness> CreateAsync()
    {
        return SchedulingTestSupport.CreateAsync(services =>
        {
            services.AddSingleton<TestHttpContextAccessor>();
            services.AddSingleton<IHttpContextAccessor>(provider => provider.GetRequiredService<TestHttpContextAccessor>());
            services.AddScoped<TestUserAccessor>();
            services.AddScoped<IUserAccessor>(provider => provider.GetRequiredService<TestUserAccessor>());
        });
    }

    private static Task<object> InvokeAsync(CalendarTestHarness harness, ClaimsPrincipal user, AIFunction tool, Dictionary<string, object> arguments, ClaimsPrincipal requestUser = null)
    {
        return harness.RunAsync(async services =>
        {
            services.GetRequiredService<TestHttpContextAccessor>().HttpContext = new DefaultHttpContext { User = requestUser ?? user, RequestServices = services };
            services.GetRequiredService<TestUserAccessor>().User = user;

            return await tool.InvokeAsync(new AIFunctionArguments(arguments) { Services = services }, TestContext.Current.CancellationToken);
        });
    }

    private sealed class TestHttpContextAccessor : IHttpContextAccessor
    {
        public HttpContext HttpContext { get; set; }
    }

    private sealed class TestUserAccessor : IUserAccessor
    {
        public ClaimsPrincipal User { get; set; }
    }
}
