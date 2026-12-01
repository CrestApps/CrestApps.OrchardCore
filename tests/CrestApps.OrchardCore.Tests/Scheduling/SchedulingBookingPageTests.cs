using System.Globalization;
using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.Scheduling.Controllers;
using CrestApps.OrchardCore.Scheduling.Models;
using CrestApps.OrchardCore.Scheduling.Services;
using CrestApps.OrchardCore.Scheduling.ViewModels;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Throttling;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Moq;
using OrchardCore.Email;
using OrchardCore.Infrastructure;
using OrchardCore.Modules;
using OrchardCore.Settings;
using static CrestApps.OrchardCore.Tests.Scheduling.SchedulingTestSupport;

namespace CrestApps.OrchardCore.Tests.Scheduling;

/// <summary>
/// SEC-P9, still open after the first round, through the public booking page: the result of sending the confirmation
/// e-mail was ignored, so on a failing provider the time stayed held with nothing sent; and a network's booking attempt
/// was spent before the form and the reCAPTCHA were checked, so failed posts used up its bookings for the hour.
/// </summary>
public sealed class SchedulingBookingPageTests
{
    [Fact]
    public async Task ABookingWhoseConfirmationEmailCantBeSent_ReleasesTheTime_AndSaysSo()
    {
        // Arrange
        var email = new Mock<IEmailService>();

        email.Setup(service => service.SendAsync(It.IsAny<MailMessage>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Failed(new LocalizedString("Down", "The provider is down.")));

        await using var harness = await CreateAsync(services => services.AddSingleton(email.Object));
        var type = await AddSelfServiceTypeAsync(harness);
        var slot = (await FindAsync(harness, type, Day, Day.AddDays(1)))[0];

        // Act
        var result = await harness.RunAsync(services => Page(services, new Mock<IAttemptLimiter>(), allowed: true).BookPost(type.Slug, Booking(slot.StartUtc)));
        var slots = await FindAsync(harness, type, Day, Day.AddDays(1));

        // Assert
        var view = Assert.IsType<ViewResult>(result);

        Assert.NotEqual("CheckEmail", view.ViewName);
        Assert.NotEmpty(Assert.IsType<NewAppointmentViewModel>(view.Model).Errors);
        Assert.Contains(slots, candidate => candidate.StartUtc == slot.StartUtc);
    }

    [Fact]
    public async Task APostThatFailsTheForm_DoesntSpendTheNetworksBookingAttempt()
    {
        // Arrange
        await using var harness = await CreateAsync(services => services.AddSingleton(Mock.Of<IEmailService>()));
        var type = await AddSelfServiceTypeAsync(harness);
        var limiter = new Mock<IAttemptLimiter>();
        var noEmail = Booking(Day.AddHours(11));

        noEmail.CustomerEmail = null;

        // Act
        var result = await harness.RunAsync(services => Page(services, limiter, allowed: true).BookPost(type.Slug, noEmail));

        // Assert
        Assert.NotEmpty(Assert.IsType<NewAppointmentViewModel>(Assert.IsType<ViewResult>(result).Model).Errors);
        limiter.Verify(value => value.AcquireAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// Round 3: the confirmation link was built from the request's Host header, which whoever posts the booking sets, so
    /// the e-mail the site sent could link to another host. It is built from the site's base URL.
    /// </summary>
    [Fact]
    public async Task TheConfirmationLink_IsBuiltFromTheSitesBaseUrl_NotTheRequestsHost()
    {
        // Arrange
        MailMessage sent = null;
        var email = new Mock<IEmailService>();

        email.Setup(service => service.SendAsync(It.IsAny<MailMessage>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback((MailMessage message, string _, CancellationToken _) => sent = message)
            .ReturnsAsync(Result.Success());

        await using var harness = await CreateAsync(services => services.AddSingleton(email.Object));
        var type = await AddSelfServiceTypeAsync(harness);
        var slot = (await FindAsync(harness, type, Day, Day.AddDays(1)))[0];

        // Act: the request's own URL helper would give the host it was sent to.
        var result = await harness.RunAsync(services => Page(services, new Mock<IAttemptLimiter>(), allowed: true, requestLink: "https://attacker.example/book/confirm").BookPost(type.Slug, Booking(slot.StartUtc)));

        // Assert
        Assert.Equal("CheckEmail", Assert.IsType<ViewResult>(result).ViewName);
        Assert.NotNull(sent);
        Assert.Contains("https://shop.example/book/confirm", sent.HtmlBody, StringComparison.Ordinal);
        Assert.DoesNotContain("attacker.example", sent.HtmlBody, StringComparison.Ordinal);
    }

    /// <summary>
    /// Review 4: with no base URL set, the link generator fell back to the request's Host header, so the e-mail could
    /// still link to whatever host the booking was posted to. Without a base URL nothing is sent and the time is released.
    /// </summary>
    [Fact]
    public async Task WithoutABaseUrl_NoConfirmationLinkIsBuiltFromTheRequestsHost()
    {
        // Arrange
        var email = new Mock<IEmailService>();

        email.Setup(service => service.SendAsync(It.IsAny<MailMessage>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success());

        await using var harness = await CreateAsync(services => services.AddSingleton(email.Object));
        var type = await AddSelfServiceTypeAsync(harness);
        var slot = (await FindAsync(harness, type, Day, Day.AddDays(1)))[0];

        // Act: the request was posted to attacker.example, and the site has no base URL.
        var result = await harness.RunAsync(services => Page(services, new Mock<IAttemptLimiter>(), allowed: true, siteUrls: SiteUrls(baseUrl: null)).BookPost(type.Slug, Booking(slot.StartUtc)));
        var slots = await FindAsync(harness, type, Day, Day.AddDays(1));

        // Assert
        Assert.NotEqual("CheckEmail", Assert.IsType<ViewResult>(result).ViewName);
        email.Verify(service => service.SendAsync(It.IsAny<MailMessage>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        Assert.Contains(slots, candidate => candidate.StartUtc == slot.StartUtc);
    }

    private static async Task<AppointmentType> AddSelfServiceTypeAsync(CalendarTestHarness harness)
    {
        var resource = await AddResourceAsync(harness, "Dr. Page");

        return await AddTypeAsync(harness, [resource.ItemId], type =>
        {
            type.Slug = "consultation";
            type.AllowSelfService = true;
            type.RequireEmailConfirmation = true;
        });
    }

    private static NewAppointmentViewModel Booking(DateTime startUtc)
        => new()
        {
            Start = startUtc.ToString("O", CultureInfo.InvariantCulture),
            CustomerName = "John Smith",
            CustomerEmail = "john@contoso.com",
        };

    private static BookingPagesController Page(IServiceProvider services, Mock<IAttemptLimiter> limiter, bool allowed, string requestLink = "https://shop.example/book/confirm", SiteUrlGenerator siteUrls = null)
    {
        limiter.Setup(value => value.AcquireAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AttemptLimitResult(allowed, allowed ? 1 : 0, TimeSpan.Zero));

        var controller = ActivatorUtilities.CreateInstance<BookingPagesController>(
            services,
            ActivatorUtilities.CreateInstance<SchedulingPageService>(services),
            limiter.Object,
            new SignedTokenService(new EphemeralDataProtectionProvider(), services.GetRequiredService<IClock>()),
            siteUrls ?? SiteUrls());
        var url = new Mock<IUrlHelper>();

        url.Setup(value => value.RouteUrl(It.IsAny<UrlRouteContext>())).Returns(requestLink);
        controller.Url = url.Object;
        var httpContext = new DefaultHttpContext { RequestServices = services };

        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        controller.TempData = new TempDataDictionary(httpContext, Mock.Of<ITempDataProvider>());

        return controller;
    }

    // The site's base URL is https://shop.example, unless another is given; the request was posted to attacker.example.
    private static SiteUrlGenerator SiteUrls(string baseUrl = "https://shop.example")
    {
        var siteService = new Mock<ISiteService>();
        siteService.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(new SiteSettings { BaseUrl = baseUrl });

        var links = new Mock<LinkGenerator>();
        links.Setup(generator => generator.GetPathByAddress(It.IsAny<RouteValuesAddress>(), It.IsAny<RouteValueDictionary>(), It.IsAny<PathString>(), It.IsAny<FragmentString>(), It.IsAny<LinkOptions>()))
            .Returns("/book/confirm");
        links.Setup(generator => generator.GetUriByAddress(It.IsAny<HttpContext>(), It.IsAny<RouteValuesAddress>(), It.IsAny<RouteValueDictionary>(), It.IsAny<RouteValueDictionary>(), It.IsAny<string>(), It.IsAny<HostString?>(), It.IsAny<PathString?>(), It.IsAny<FragmentString>(), It.IsAny<LinkOptions>()))
            .Returns("https://attacker.example/book/confirm");

        var request = new DefaultHttpContext();
        request.Request.Scheme = "https";
        request.Request.Host = new HostString("attacker.example");

        return new SiteUrlGenerator(siteService.Object, new HttpContextAccessor { HttpContext = request }, links.Object);
    }
}
