using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Calendars.AI;
using CrestApps.OrchardCore.Calendars.Controllers;
using CrestApps.OrchardCore.Calendars.Core.ICalendar;
using CrestApps.OrchardCore.Calendars.Core.Services;
using CrestApps.OrchardCore.Calendars.Models;
using CrestApps.OrchardCore.Calendars.Services;
using CrestApps.OrchardCore.Calendars.ViewModels;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Calendars;

/// <summary>
/// Pins what the subscription address page moved into <see cref="CalendarFeedAddress"/>: a new address is a fresh random
/// token stored only as its hash and protected, and removing the address clears it.
/// </summary>
public sealed class CalendarFeedAddressTests
{
    private const string CalendarId = "calendar-1";

    private static readonly IDataProtectionProvider _dataProtection = new EphemeralDataProtectionProvider();

    /// <summary>
    /// Making a new address replaces the old token with a new random one, kept only as its hash and protected.
    /// </summary>
    [Fact]
    public void Reset_MakesANewToken_AndStoresOnlyItsHashAndAProtectedCopy()
    {
        // Arrange
        var calendar = new Calendar { FeedToken = "old-token" };

        // Act
        CalendarFeedAddress.Reset(calendar, remove: false, _dataProtection);
        var first = CalendarFeedTokens.Read(calendar, _dataProtection).Value;
        var firstHash = calendar.FeedTokenHash;
        CalendarFeedAddress.Reset(calendar, remove: false, _dataProtection);
        var second = CalendarFeedTokens.Read(calendar, _dataProtection).Value;

        // Assert
        Assert.Null(calendar.FeedToken);
        Assert.False(string.IsNullOrEmpty(first));
        Assert.False(string.IsNullOrEmpty(second));
        Assert.NotEqual("old-token", first);
        Assert.NotEqual(first, second);
        Assert.NotEqual(firstHash, calendar.FeedTokenHash);
        Assert.DoesNotContain(second, calendar.ProtectedFeedToken, StringComparison.Ordinal);
    }

    /// <summary>
    /// Removing the address clears the token, so the old address stops working.
    /// </summary>
    [Fact]
    public void Reset_Remove_ClearsTheToken()
    {
        // Arrange
        var calendar = new Calendar { FeedToken = "old-token", FeedTokenHash = "old-hash", ProtectedFeedToken = "old-protected" };

        // Act
        CalendarFeedAddress.Reset(calendar, remove: true, _dataProtection);

        // Assert
        Assert.Null(calendar.FeedToken);
        Assert.Null(calendar.FeedTokenHash);
        Assert.Null(calendar.ProtectedFeedToken);
    }

    /// <summary>
    /// An address can be removed whatever the calendar's type.
    /// </summary>
    /// <param name="type">The calendar's type.</param>
    [Theory]
    [InlineData(CalendarTestHarness.General)]
    [InlineData("NotAvailable")]
    public async Task Remove_StopsTheAddress(string type)
    {
        // Arrange
        await using var harness = await CreateHarnessAsync();
        var token = await CreateCalendarWithAddressAsync(harness, type);

        // Act
        var notice = await PostAsync(harness, remove: true);

        // Assert
        Assert.Equal((NotifyType.Success, "The subscription address has been removed."), notice);
        Assert.Null(await FindByAddressAsync(harness, token));
    }

    /// <summary>
    /// A new address needs a calendar that can be saved. The page says why when it can't, and the address stays as it was.
    /// </summary>
    [Fact]
    public async Task ANewAddress_SaysWhyItWasNotMade()
    {
        // Arrange
        await using var harness = await CreateHarnessAsync();
        var token = await CreateCalendarWithAddressAsync(harness, "NotAvailable");

        // Act
        var (kind, text) = await PostAsync(harness, remove: false);

        // Assert
        Assert.Equal(NotifyType.Error, kind);
        Assert.Equal("The subscription address was not changed: The calendar type 'NotAvailable' is not available. Enable the feature that adds it.", text);
        Assert.NotNull(await FindByAddressAsync(harness, token));
    }

    /// <summary>
    /// The AI tool removes an address as the page does.
    /// </summary>
    [Fact]
    public async Task TheTool_RemovesTheAddress()
    {
        // Arrange
        await using var harness = await CreateHarnessAsync();
        var token = await CreateCalendarWithAddressAsync(harness, "NotAvailable");

        // Act
        var result = await harness.RunAsync(async services =>
        {
            services.GetRequiredService<IHttpContextAccessor>().HttpContext = new DefaultHttpContext { User = Manager(), RequestServices = services };

            return await new ResetCalendarFeedAddressTool().InvokeAsync(
                new AIFunctionArguments(new Dictionary<string, object> { ["calendarId"] = CalendarId, ["action"] = "remove" }) { Services = services },
                TestContext.Current.CancellationToken);
        });

        // Assert
        Assert.Contains("The subscription address has been removed.", result.ToString(), StringComparison.Ordinal);
        Assert.Null(await FindByAddressAsync(harness, token));
    }

    private static ClaimsPrincipal Manager()
        => CalendarTestHarness.User("admin", CalendarPermissions.ManageAllCalendars.Name);

    private static Task<CalendarTestHarness> CreateHarnessAsync()
        => CalendarTestHarness.CreateAsync(services => services
            .AddSingleton(_dataProtection)
            .AddScoped<ICalendarImporter>()
            .AddSingleton<IHttpContextAccessor, HttpContextAccessor>());

    // Stored as it is, without the calendar service's checks.
    private static Task<string> CreateCalendarWithAddressAsync(CalendarTestHarness harness, string type)
        => harness.RunAsync(async services =>
        {
            var calendar = new Calendar { ItemId = CalendarId, Name = "Boardroom", Type = type };
            CalendarFeedAddress.Reset(calendar, remove: false, _dataProtection);
            await services.GetRequiredService<ICalendarStore>().CreateAsync(calendar, TestContext.Current.CancellationToken);

            return CalendarFeedTokens.Read(calendar, _dataProtection).Value;
        });

    private static Task<Calendar> FindByAddressAsync(CalendarTestHarness harness, string token)
        => harness.RunAsync(services => services.GetRequiredService<ICalendarStore>().FindByFeedTokenAsync(token, TestContext.Current.CancellationToken), commit: false);

    // Posts the address page, and returns the one notice it shows.
    private static Task<(NotifyType Type, string Text)> PostAsync(CalendarTestHarness harness, bool remove)
        => harness.RunAsync(async services =>
        {
            var notifier = new RecordingNotifier();
            var controller = ActivatorUtilities.CreateInstance<CalendarFeedsController>(
                services,
                notifier,
                Mock.Of<IDisplayManager<CalendarFeedViewModel>>(),
                Mock.Of<IUpdateModelAccessor>(),
                new PassThroughHtmlLocalizer<CalendarFeedsController>());
            controller.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = Manager(), RequestServices = services } };
            controller.Url = Mock.Of<IUrlHelper>();

            Assert.IsType<RedirectToActionResult>(await controller.FeedPost(CalendarId, remove));

            var entry = Assert.Single(notifier.Entries);
            using var writer = new StringWriter();
            entry.Message.WriteTo(writer, HtmlEncoder.Default);

            return (entry.Type, WebUtility.HtmlDecode(writer.ToString()));
        });
}
