using System.Globalization;
using System.Net;
using System.Security.Claims;
using System.Text.Json;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Orchestration;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Security;
using CrestApps.OrchardCore.AI.Core.ApiKeys;
using CrestApps.OrchardCore.AI.Core.Conversations;
using CrestApps.OrchardCore.Core.Throttling;
using CrestApps.OrchardCore.Scheduling;
using CrestApps.OrchardCore.Scheduling.AI;
using CrestApps.OrchardCore.Scheduling.Models;
using CrestApps.OrchardCore.Scheduling.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Throttling;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OrchardCore.Environment.Shell;
using OrchardCore.Locking;
using OrchardCore.Modules;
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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task BookAppointment_ForACustomer_CountsUnderTheBookingPagesLimit(bool fromAStorefrontPage)
    {
        // Arrange: a storefront page's tool call runs as a visitor, in the request of the customer's own browser.
        await using var harness = await CreateAsync();
        var type = await AddOnlineTypeAsync(harness);
        using var path = fromAStorefrontPage ? AIToolCallPath.Begin(AIToolCallPath.WebMcp) : null;
        var results = new List<string>();

        // Act
        for (var i = 0; i < 11; i++)
        {
            results.Add(Assert.IsType<string>(await InvokeAsync(harness, _visitor, new BookAppointmentTool(), Booking(type, Day.AddYears(-1)), fromAStorefrontPage ? _staff : null, "203.0.113.7", !fromAStorefrontPage)));
        }

        var otherNetwork = await InvokeAsync(harness, _visitor, new BookAppointmentTool(), Booking(type, Day.AddHours(10)), address: "198.51.100.9");

        // Assert
        Assert.All(results.Take(10), result => Assert.DoesNotContain("too many bookings", result, StringComparison.Ordinal));
        Assert.StartsWith("Not booked: too many bookings were made in a short time. The customer can try again in ", results[^1], StringComparison.Ordinal);
        Assert.StartsWith("{", Assert.IsType<string>(otherNetwork), StringComparison.Ordinal);
        Assert.Equal(0, await RemainingAsync(harness, SchedulingConstants.AttemptPolicies.BookingNetwork, "203.0.113.7"));
    }

    /// <summary>
    /// A phone call or a text conversation runs in a request of its provider or of a staff member, whose address says nothing
    /// of the customer: each conversation counts on its own.
    /// </summary>
    [Fact]
    public async Task BookAppointment_InAPhoneCall_CountsByTheCall()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var type = await AddOnlineTypeAsync(harness);
        var results = new List<string>();

        // Act
        for (var i = 0; i < 12; i++)
        {
            using var call = AIConversationScope.Begin(new AIConversationContext
            {
                Channel = AIConversationChannels.Phone,
                Session = new AIChatSession { SessionId = i < 11 ? "call-1" : "call-2" },
            });

            results.Add(Assert.IsType<string>(await InvokeAsync(harness, _visitor, new BookAppointmentTool(), Booking(type, Day.AddYears(-1)), _staff, "203.0.113.7")));
        }

        // Assert
        Assert.Equal([10], results.Index().Where(result => result.Item.Contains("too many bookings", StringComparison.Ordinal)).Select(result => result.Index));
        Assert.Equal(10, await RemainingAsync(harness, SchedulingConstants.AttemptPolicies.BookingNetwork, "203.0.113.7"));
    }

    /// <summary>
    /// A text or an e-mail names its sender, who can start another conversation at any time: they count by their address, in
    /// all their conversations.
    /// </summary>
    [Theory]
    [InlineData(AIConversationChannels.Sms, "+15550100", "+15550100")]
    [InlineData(AIConversationChannels.Email, "ana@contoso.com", "Ana@Contoso.com")]
    public async Task BookAppointment_InATextOrEmailConversation_CountsByTheSender(string channel, string address, string sameAddress)
    {
        // Arrange
        await using var harness = await CreateAsync();
        var type = await AddOnlineTypeAsync(harness);
        var results = new List<string>();

        // Act
        for (var i = 0; i < 12; i++)
        {
            using var conversation = AIConversationScope.Begin(new AIConversationContext
            {
                Channel = channel,
                Session = new AIChatSession { SessionId = "session-" + i },
                CustomerAddress = i < 10 ? address : i == 10 ? sameAddress : "someone-else",
            });

            results.Add(Assert.IsType<string>(await InvokeAsync(harness, _visitor, new BookAppointmentTool(), Booking(type, Day.AddYears(-1)), _staff, "203.0.113.7")));
        }

        // Assert
        Assert.Equal([10], results.Index().Where(result => result.Item.Contains("too many bookings", StringComparison.Ordinal)).Select(result => result.Index));
    }

    /// <summary>
    /// A browser key stands in a web page, so its request comes from the visitor's own browser: they count by their network,
    /// as in the site's chat. Everybody who uses the key has its user id, so nobody counts by that.
    /// </summary>
    [Theory]
    [InlineData("203.0.113.7", 9, 120)]
    [InlineData("10.0.0.4", 10, 119)]
    public async Task BookAppointment_WithABrowserKey_CountsByTheVisitorsNetwork(string address, int remaining, int remainingShared)
    {
        // Arrange
        await using var harness = await CreateAsync();
        var type = await AddOnlineTypeAsync(harness);
        var caller = AIApiKeys.CreatePrincipal(new AIApiKey { ItemId = "key", Name = "Web site", Kind = AIApiKeyKind.Browser, AllowedProfileIds = ["profile"] }, []);

        // Act
        await InvokeAsync(harness, caller, new BookAppointmentTool(), Booking(type, Day.AddYears(-1)), address: address);

        // Assert
        Assert.Equal(remaining, await RemainingAsync(harness, SchedulingConstants.AttemptPolicies.BookingNetwork, address));
        Assert.Equal(remainingShared, await RemainingAsync(harness, SchedulingConstants.AttemptPolicies.BookingProxy, address));
    }

    /// <summary>
    /// An MCP or A2A client, a server API key or a workflow's AI task speaks for many customers, and the work after a chat runs
    /// in anyone's request. They count by the address, with the number of an address that many visitors share, and apart from
    /// the visitors of the booking page at that address.
    /// </summary>
    [Theory]
    [InlineData(AIToolCallPath.Mcp, false, false)]
    [InlineData(AIToolCallPath.A2A, false, true)]
    [InlineData(AIToolCallPath.PostSession, false, true)]
    [InlineData(AIToolCallPath.Chat, true, true)]
    [InlineData(null, false, false)]
    public async Task BookAppointment_ForAClientOfManyCustomers_CountsByItsAddress_WithTheHigherNumber(string callPath, bool withAnApiKey, bool inAChatSession)
    {
        // Arrange
        await using var harness = await CreateAsync();
        var type = await AddOnlineTypeAsync(harness);
        using var path = callPath is null ? null : AIToolCallPath.Begin(callPath);
        var caller = withAnApiKey ? AIApiKeys.CreatePrincipal(new AIApiKey { ItemId = "key", Kind = AIApiKeyKind.Server }, []) : _visitor;

        // Act
        await InvokeAsync(harness, caller, new BookAppointmentTool(), Booking(type, Day.AddYears(-1)), address: "203.0.113.7", inAChatSession: inAChatSession);

        // Assert
        Assert.Equal(10, await RemainingAsync(harness, SchedulingConstants.AttemptPolicies.BookingNetwork, "203.0.113.7"));
        Assert.Equal(120, await RemainingAsync(harness, SchedulingConstants.AttemptPolicies.BookingProxy, "203.0.113.7"));
        Assert.Equal(119, await RemainingAsync(harness, SchedulingConstants.AttemptPolicies.BookingProxy, "client:203.0.113.7"));
    }

    /// <summary>
    /// A chat goes on for a while after its page went away. No request says who the visitor is then, but the session keeps a
    /// hash of the network it was started from.
    /// </summary>
    [Fact]
    public async Task BookAppointment_InAChatWhoseRequestEnded_CountsByTheSessionsNetwork()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var type = await AddOnlineTypeAsync(harness);
        var results = new List<string>();

        // Act
        for (var i = 0; i < 12; i++)
        {
            using var invocation = AIInvocationScope.Begin();
            invocation.Context.ChatSession = new AIChatSession { SessionId = "session-" + i, RemoteAddressHash = i < 11 ? "network-1" : "network-2" };

            results.Add(Assert.IsType<string>(await harness.RunAsync(async services =>
            {
                services.GetRequiredService<TestHttpContextAccessor>().HttpContext = null;
                services.GetRequiredService<TestUserAccessor>().User = _visitor;

                return await new BookAppointmentTool().InvokeAsync(new AIFunctionArguments(Booking(type, Day.AddYears(-1))) { Services = services }, TestContext.Current.CancellationToken);
            })));
        }

        // Assert
        Assert.Equal([10], results.Index().Where(result => result.Item.Contains("too many bookings", StringComparison.Ordinal)).Select(result => result.Index));
        Assert.Equal(120, await RemainingAsync(harness, SchedulingConstants.AttemptPolicies.BookingProxy, ClientNetworkKey.Unknown));
    }

    /// <summary>
    /// A site that stores the address as plain text keeps no hash of it. The chats whose page went away count by the network
    /// of that address then, as with a hash, and not together.
    /// </summary>
    [Fact]
    public async Task BookAppointment_InAChatThatKeepsThePlainAddress_WhoseRequestEnded_CountsByItsNetwork()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var type = await AddOnlineTypeAsync(harness);

        // Act
        foreach (var address in new[] { "203.0.113.7", "203.0.113.7", "203.0.113.8", "2001:db8:1:2::3", "2001:db8:1:2::4" })
        {
            using var invocation = AIInvocationScope.Begin();
            invocation.Context.ChatSession = new AIChatSession { SessionId = "session-" + address, RemoteAddress = address };

            await harness.RunAsync(async services =>
            {
                services.GetRequiredService<TestHttpContextAccessor>().HttpContext = null;
                services.GetRequiredService<TestUserAccessor>().User = _visitor;

                return await new BookAppointmentTool().InvokeAsync(new AIFunctionArguments(Booking(type, Day.AddYears(-1))) { Services = services }, TestContext.Current.CancellationToken);
            });
        }

        // Assert
        Assert.Equal(8, await RemainingAsync(harness, SchedulingConstants.AttemptPolicies.BookingNetwork, "chat:203.0.113.7"));
        Assert.Equal(9, await RemainingAsync(harness, SchedulingConstants.AttemptPolicies.BookingNetwork, "chat:203.0.113.8"));
        Assert.Equal(8, await RemainingAsync(harness, SchedulingConstants.AttemptPolicies.BookingNetwork, "chat:" + ClientNetworkKey.FromAddress("2001:db8:1:2::3")));
        Assert.Equal(10, await RemainingAsync(harness, SchedulingConstants.AttemptPolicies.BookingNetwork, "chat:" + ClientNetworkKey.Unknown));
    }

    /// <summary>
    /// A site can store neither the address nor a hash of it. The chats whose page went away have one number together then,
    /// that of a network, and take nothing from the number of the requests without an address.
    /// </summary>
    [Fact]
    public async Task BookAppointment_InAChatWithoutANetwork_WhoseRequestEnded_CountsWithTheOthers()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var type = await AddOnlineTypeAsync(harness);

        // Act
        foreach (var session in new[] { "session-1", "session-2" })
        {
            using var invocation = AIInvocationScope.Begin();
            invocation.Context.ChatSession = new AIChatSession { SessionId = session };

            await harness.RunAsync(async services =>
            {
                services.GetRequiredService<TestHttpContextAccessor>().HttpContext = null;
                services.GetRequiredService<TestUserAccessor>().User = _visitor;

                return await new BookAppointmentTool().InvokeAsync(new AIFunctionArguments(Booking(type, Day.AddYears(-1))) { Services = services }, TestContext.Current.CancellationToken);
            });
        }

        // Assert
        Assert.Equal(8, await RemainingAsync(harness, SchedulingConstants.AttemptPolicies.BookingNetwork, "chat:" + ClientNetworkKey.Unknown));
        Assert.Equal(120, await RemainingAsync(harness, SchedulingConstants.AttemptPolicies.BookingProxy, ClientNetworkKey.Unknown));
    }

    [Fact]
    public async Task BookAppointment_InAServersChatWhoseRequestEnded_CountsAsAClient()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var type = await AddOnlineTypeAsync(harness);
        using var invocation = AIInvocationScope.Begin();
        invocation.Context.ChatSession = new AIChatSession { SessionId = "session", RemoteAddressHash = "network" };

        // Act
        await harness.RunAsync(async services =>
        {
            services.GetRequiredService<TestHttpContextAccessor>().HttpContext = null;
            services.GetRequiredService<TestUserAccessor>().User = AIApiKeys.CreatePrincipal(new AIApiKey { ItemId = "key", Kind = AIApiKeyKind.Server }, []);

            return await new BookAppointmentTool().InvokeAsync(new AIFunctionArguments(Booking(type, Day.AddYears(-1))) { Services = services }, TestContext.Current.CancellationToken);
        });

        // Assert
        Assert.Equal(10, await RemainingAsync(harness, SchedulingConstants.AttemptPolicies.BookingNetwork, "chat:network"));
        Assert.Equal(119, await RemainingAsync(harness, SchedulingConstants.AttemptPolicies.BookingProxy, "client:" + ClientNetworkKey.Unknown));
    }

    [Fact]
    public async Task BookAppointment_InAStaffMembersSimulation_DoesntCount()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var type = await AddOnlineTypeAsync(harness);
        using var simulation = AIConversationScope.Begin(new AIConversationContext { Channel = AIConversationChannels.Chat, IsSimulation = true });

        // Act
        await InvokeAsync(harness, _visitor, new BookAppointmentTool(), Booking(type, Day.AddYears(-1)), _staff, "203.0.113.7", inAChatSession: false);

        // Assert
        Assert.Equal(10, await RemainingAsync(harness, SchedulingConstants.AttemptPolicies.BookingNetwork, "203.0.113.7"));
        Assert.Equal(120, await RemainingAsync(harness, SchedulingConstants.AttemptPolicies.BookingProxy, "client:203.0.113.7"));
    }

    [Fact]
    public async Task BookAppointment_ForStaff_OrWithoutAnEmailAddress_DoesntCount()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var type = await AddOnlineTypeAsync(harness);
        var noEmail = Booking(type, Day.AddHours(10));
        noEmail.Remove("customerEmail");

        // Act
        await InvokeAsync(harness, _staff, new BookAppointmentTool(), Booking(type, Day.AddHours(11)), address: "203.0.113.7");
        await InvokeAsync(harness, _visitor, new BookAppointmentTool(), noEmail, address: "203.0.113.7");

        // Assert
        Assert.Equal(10, await RemainingAsync(harness, SchedulingConstants.AttemptPolicies.BookingNetwork, "203.0.113.7"));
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
        Assert.Equal("The appointment is cancelled.", staff);
    }

    [Fact]
    public async Task ChangeAppointment_WithoutAProof_IsForStaffWhoManageAppointments()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var type = await AddOnlineTypeAsync(harness);
        var booked = await BookAsync(harness, Request(type, Day.AddHours(10)));
        var move = new Dictionary<string, object> { ["appointmentId"] = booked.Appointment.ItemId, ["action"] = "move", ["newStartUtc"] = Utc(Day.AddHours(14)).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture) };

        // Act
        var visitor = await InvokeAsync(harness, _visitor, new ChangeAppointmentTool(), new(move));
        var wrongProof = await InvokeAsync(harness, _staff, new ChangeAppointmentTool(), new(move) { ["proof"] = "maria@contoso.com" });
        var unchanged = await harness.RunAsync(services => services.GetRequiredService<IAppointmentService>().FindByIdAsync(booked.Appointment.ItemId), commit: false);
        var staff = await InvokeAsync(harness, _staff, new ChangeAppointmentTool(), new(move));
        var moved = await harness.RunAsync(services => services.GetRequiredService<IAppointmentService>().FindByIdAsync(booked.Appointment.ItemId), commit: false);

        // Assert
        Assert.Equal("Nothing was changed: give the manage code from the booking as proof.", visitor);
        Assert.Equal("No appointment matches that id and proof.", wrongProof);
        Assert.Equal(Utc(Day.AddHours(10)), unchanged.StartUtc);
        Assert.Equal("The appointment is moved to 2026-11-03T14:00-05:00.", staff);
        Assert.Equal(Utc(Day.AddHours(14)), moved.StartUtc);
    }

    [Fact]
    public async Task FindAppointmentSlots_ReadsDaysInTheSitesTimeZone_TheLastOneToItsEnd()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var type = await AddOnlineTypeAsync(harness);
        var day = Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        // Act
        var wholeDay = JsonElement.Parse(Assert.IsType<string>(await InvokeAsync(harness, _staff, new FindAppointmentSlotsTool(), new() { ["appointmentTypeId"] = type.ItemId, ["from"] = day, ["to"] = day })));
        var afternoon = JsonElement.Parse(Assert.IsType<string>(await InvokeAsync(harness, _staff, new FindAppointmentSlotsTool(), new() { ["appointmentTypeId"] = type.ItemId, ["from"] = day + "T14:00", ["to"] = day })));
        var unreadable = await InvokeAsync(harness, _staff, new FindAppointmentSlotsTool(), new() { ["appointmentTypeId"] = type.ItemId, ["from"] = "next Tuesday", ["to"] = day });
        var starts = wholeDay.EnumerateArray().Select(slot => slot.GetProperty("startUtc").GetString()).ToArray();

        // Assert
        Assert.NotEmpty(starts);
        Assert.All(starts, start => Assert.Equal(Day.Date, TimeZoneInfo.ConvertTimeFromUtc(DateTime.Parse(start, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal), TimeZoneInfo.FindSystemTimeZoneById("America/New_York")).Date));
        Assert.Equal(Utc(Day.AddHours(14)), DateTime.Parse(afternoon[0].GetProperty("startUtc").GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal));
        Assert.StartsWith("Give from and to as days", Assert.IsType<string>(unreadable), StringComparison.Ordinal);
    }

    [Fact]
    public async Task FindAppointmentSlots_LooksTwoWeeksAhead_TheFourteenthDayIncluded()
    {
        // Arrange: one afternoon a day can be booked.
        await using var harness = await CreateAsync();
        var resource = await AddResourceAsync(harness, "Dr. Lee");
        var type = await AddTypeAsync(harness, [resource.ItemId], type => { type.DurationMinutes = 240; type.SlotIntervalMinutes = 240; });

        // Act
        var slots = JsonElement.Parse(Assert.IsType<string>(await InvokeAsync(harness, _staff, new FindAppointmentSlotsTool(), new() { ["appointmentTypeId"] = type.ItemId, ["from"] = Text(Day), ["to"] = Text(Day.AddDays(40)) })));
        var tooFar = await InvokeAsync(harness, _staff, new FindAppointmentSlotsTool(), new() { ["appointmentTypeId"] = type.ItemId, ["from"] = "9999-12-31", ["to"] = "9999-12-31" });

        // Assert
        var last = slots.EnumerateArray().Last().GetProperty("startUtc").GetString();
        Assert.Equal(Utc(Day.AddDays(14).AddHours(13)), DateTime.Parse(last, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal));
        Assert.Equal("No time is open that far ahead. Give an earlier day.", tooFar);

        static string Text(DateTime day)
            => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    [Fact]
    public async Task FindAppointmentSlots_TellsWhetherOneTimeIsOpen_AndTheNextOnesWhenItIsNot()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var type = await AddOnlineTypeAsync(harness);
        var day = Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        Task<object> FindAsync(string from, string to)
            => InvokeAsync(harness, _staff, new FindAppointmentSlotsTool(), new() { ["appointmentTypeId"] = type.ItemId, ["from"] = day + from, ["to"] = day + to });

        // Act
        var open = JsonElement.Parse(Assert.IsType<string>(await FindAsync("T14:00", "T14:00")));
        var night = JsonElement.Parse(Assert.IsType<string>(await FindAsync("T02:00", "T02:00")));
        var backwards = await FindAsync("T14:00", "T10:00");

        // Assert
        Assert.Equal(Utc(Day.AddHours(14)), Start(open[0]));
        Assert.Equal(1, open.GetArrayLength());
        Assert.Equal("No time is open then. These are the next open times.", night.GetProperty("message").GetString());
        Assert.Equal(5, night.GetProperty("next").GetArrayLength());
        Assert.Equal(Day.Date, TimeZoneInfo.ConvertTimeFromUtc(Start(night.GetProperty("next")[0]), TimeZoneInfo.FindSystemTimeZoneById("America/New_York")).Date);
        Assert.Equal("Give a to that is not before from.", backwards);

        static DateTime Start(JsonElement slot)
            => DateTime.Parse(slot.GetProperty("startUtc").GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal);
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

            // The limiter with the policies the booking pages register.
            var policies = new ServiceCollection();
            new SelfServiceStartup().ConfigureServices(policies);
            services.AddSingleton<IAttemptLimiter>(new DistributedAttemptLimiter(
                new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions())),
                new LocalLock(NullLogger<LocalLock>.Instance),
                new ShellSettings { Name = "Default" },
                new Clock(),
                policies.BuildServiceProvider().GetRequiredService<IOptions<AttemptLimitOptions>>(),
                NullLogger<DistributedAttemptLimiter>.Instance));
        });
    }

    private static async Task<AppointmentType> AddOnlineTypeAsync(CalendarTestHarness harness)
        => await AddTypeAsync(harness, [(await AddResourceAsync(harness, "Dr. Lee")).ItemId], type => type.AllowSelfService = true);

    private static Task<int> RemainingAsync(CalendarTestHarness harness, string policy, string key)
        => harness.RunAsync(async services => (await services.GetRequiredService<IAttemptLimiter>().PeekAsync(policy, key, TestContext.Current.CancellationToken)).Remaining);

    private static Task<object> InvokeAsync(CalendarTestHarness harness, ClaimsPrincipal user, AIFunction tool, Dictionary<string, object> arguments, ClaimsPrincipal requestUser = null, string address = null, bool inAChatSession = true)
    {
        return harness.RunAsync(async services =>
        {
            // The chat hub and the chat API open a scope for each turn, with its session.
            using var invocation = AIInvocationScope.Begin();
            invocation.Context.ChatSession = inAChatSession ? new AIChatSession { SessionId = "chat" } : null;

            var httpContext = new DefaultHttpContext { User = requestUser ?? user, RequestServices = services };
            httpContext.Connection.RemoteIpAddress = address is null ? null : IPAddress.Parse(address);

            services.GetRequiredService<TestHttpContextAccessor>().HttpContext = httpContext;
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
