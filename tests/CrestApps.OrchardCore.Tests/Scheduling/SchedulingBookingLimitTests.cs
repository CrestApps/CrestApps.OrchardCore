using System.Globalization;
using System.Net;
using System.Security.Claims;
using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.Core.Throttling;
using CrestApps.OrchardCore.Scheduling;
using CrestApps.OrchardCore.Scheduling.Controllers;
using CrestApps.OrchardCore.Scheduling.Models;
using CrestApps.OrchardCore.Scheduling.Services;
using CrestApps.OrchardCore.Scheduling.ViewModels;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Throttling;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Environment.Shell;
using OrchardCore.Locking;
using OrchardCore.Modules;
using OrchardCore.ReCaptcha.Configuration;
using OrchardCore.ReCaptcha.Services;
using OrchardCore.Settings;
using static CrestApps.OrchardCore.Tests.Scheduling.SchedulingTestSupport;

namespace CrestApps.OrchardCore.Tests.Scheduling;

/// <summary>
/// The limit on bookings from the public booking page (#1789). Behind a proxy whose forwarded address no one applied, every
/// visitor has the proxy's address: counted by it, ten bookings an hour were all the site took, and the next visitor was
/// refused with a JSON body in place of the page.
/// </summary>
public sealed class SchedulingBookingLimitTests
{
    private const string UnappliedProxy = "10.0.0.4";

    // A proxy that connects over a Unix socket: the connection has no address.
    private const string SocketProxy = null;

    [Theory]
    [InlineData(UnappliedProxy)]
    [InlineData(SocketProxy)]
    public async Task AVisitorBehindAProxyNoOneApplied_CanBook_AfterAnotherVisitorMadeTenBookings(string proxy)
    {
        // Arrange
        await using var harness = await CreateAsync();
        var type = await AddSelfServiceTypeAsync(harness);
        var limiter = CreateLimiter();

        for (var i = 0; i < 10; i++)
        {
            Assert.IsType<RedirectToRouteResult>((await PostAsync(harness, limiter, type, await FindSlotAsync(harness, type), proxy)).Result);
        }

        // Act
        var (result, response) = await PostAsync(harness, limiter, type, await FindSlotAsync(harness, type), proxy);

        // Assert
        Assert.IsType<RedirectToRouteResult>(result);
        Assert.Equal(StatusCodes.Status200OK, response.StatusCode);
    }

    /// <summary>
    /// The visitors behind such a proxy share its address, so together they still have a limit. Signing in, with an account of
    /// one's own or with many, doesn't get around it.
    /// </summary>
    [Theory]
    [InlineData(UnappliedProxy, false)]
    [InlineData(UnappliedProxy, true)]
    [InlineData(SocketProxy, false)]
    [InlineData(SocketProxy, true)]
    public async Task VisitorsBehindAProxyNoOneApplied_AreRefused_OnceTheLimitTheyShareIsReached(string proxy, bool signedIn)
    {
        // Arrange
        await using var harness = await CreateAsync();
        var type = await AddSelfServiceTypeAsync(harness);
        var limiter = CreateLimiter();
        var statuses = new List<int>();

        // Act: a time that isn't open is counted too, and takes no slot.
        for (var i = 0; i < 121; i++)
        {
            statuses.Add((await PostAsync(harness, limiter, type, Day.AddYears(-1), proxy, signedIn ? $"customer{i}" : null)).Response.StatusCode);
        }

        // Assert
        Assert.All(statuses.Take(120), status => Assert.Equal(StatusCodes.Status200OK, status));
        Assert.Equal(StatusCodes.Status429TooManyRequests, statuses[^1]);

        // Somebody with another private address, as on a site for an office network, has a limit of their own.
        Assert.Equal(StatusCodes.Status200OK, (await PostAsync(harness, limiter, type, Day.AddYears(-1), "10.0.0.5")).Response.StatusCode);
    }

    [Fact]
    public async Task ASignedInCustomerBehindAProxyNoOneApplied_IsLimitedOnTheirOwn()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var type = await AddSelfServiceTypeAsync(harness);
        var limiter = CreateLimiter();

        for (var i = 0; i < 10; i++)
        {
            Assert.Equal(StatusCodes.Status200OK, (await PostAsync(harness, limiter, type, Day.AddYears(-1), UnappliedProxy, "ana")).Response.StatusCode);
        }

        // Act
        var again = await PostAsync(harness, limiter, type, Day.AddYears(-1), UnappliedProxy, "ana");
        var otherCustomer = await PostAsync(harness, limiter, type, Day.AddYears(-1), UnappliedProxy, "ben");
        var guest = await PostAsync(harness, limiter, type, Day.AddYears(-1), UnappliedProxy);

        // Assert
        Assert.Equal(StatusCodes.Status429TooManyRequests, again.Response.StatusCode);
        Assert.Equal(StatusCodes.Status200OK, otherCustomer.Response.StatusCode);
        Assert.Equal(StatusCodes.Status200OK, guest.Response.StatusCode);
    }

    /// <summary>
    /// A visitor whose own address reaches the site is limited as before, signed in or not: an account costs a script nothing.
    /// </summary>
    [Fact]
    public async Task AVisitorWithAnAddressOfTheirOwn_GetsTenBookingsAnHour_WhateverAccountTheyUse()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var type = await AddSelfServiceTypeAsync(harness);
        var limiter = CreateLimiter();

        for (var i = 0; i < 10; i++)
        {
            Assert.Equal(StatusCodes.Status200OK, (await PostAsync(harness, limiter, type, Day.AddYears(-1), "203.0.113.7")).Response.StatusCode);
        }

        // Act
        var again = await PostAsync(harness, limiter, type, Day.AddYears(-1), "203.0.113.7");
        var signedIn = await PostAsync(harness, limiter, type, Day.AddYears(-1), "203.0.113.7", "ana");
        var otherNetwork = await PostAsync(harness, limiter, type, Day.AddYears(-1), "198.51.100.9");

        // Assert
        Assert.Equal(StatusCodes.Status429TooManyRequests, again.Response.StatusCode);
        Assert.Equal(StatusCodes.Status429TooManyRequests, signedIn.Response.StatusCode);
        Assert.Equal(StatusCodes.Status200OK, otherNetwork.Response.StatusCode);
    }

    /// <summary>
    /// The address of the connection decides who a post counts as. A forwarded address that no trusted proxy gave, a cookie or
    /// the lack of one changes nothing.
    /// </summary>
    [Theory]
    [InlineData("203.0.113.7", null, 10)]
    [InlineData(UnappliedProxy, null, 120)]
    [InlineData(UnappliedProxy, "ana", 10)]
    [InlineData(SocketProxy, null, 120)]
    [InlineData(SocketProxy, "ana", 10)]
    public async Task WhatARequestSaysOfItself_DoesntChangeWhoItCountsAs(string address, string userName, int limit)
    {
        // Arrange
        await using var harness = await CreateAsync();
        var type = await AddSelfServiceTypeAsync(harness);
        var limiter = CreateLimiter();
        var statuses = new List<int>();

        // Act: each post names another address and another cookie, the first one neither.
        for (var i = 0; i <= limit; i++)
        {
            var post = i;

            statuses.Add((await PostAsync(harness, limiter, type, Day.AddYears(-1), address, userName, configure: request =>
            {
                if (post > 0)
                {
                    request.Headers["X-Forwarded-For"] = $"198.51.100.{post}";
                    request.Headers["Forwarded"] = $"for=198.51.100.{post}";
                    request.Headers["X-Real-IP"] = $"198.51.100.{post}";
                    request.Headers.Cookie = $"visitor={post}";
                }
            })).Response.StatusCode);
        }

        // Assert
        Assert.All(statuses.Take(limit), status => Assert.Equal(StatusCodes.Status200OK, status));
        Assert.Equal(StatusCodes.Status429TooManyRequests, statuses[^1]);
    }

    [Fact]
    public async Task ARefusedBooking_ShowsTheBookingPageAgain_WithWhatWasTyped()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var type = await AddSelfServiceTypeAsync(harness);
        var slot = await FindSlotAsync(harness, type);
        var limiter = new Mock<IAttemptLimiter>();

        limiter.Setup(value => value.AcquireAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AttemptLimitResult(false, 0, TimeSpan.FromSeconds(1501)));

        // Act
        var (result, response) = await PostAsync(harness, limiter.Object, type, slot, "203.0.113.7");

        // Assert: still a refusal to a client, and a page the visitor can send again.
        Assert.Equal(StatusCodes.Status429TooManyRequests, response.StatusCode);
        Assert.Equal("1501", response.Headers.RetryAfter.ToString());

        var view = Assert.IsType<ViewResult>(result);
        var model = Assert.IsType<NewAppointmentViewModel>(view.Model);

        Assert.Equal(nameof(BookingPagesController.Book), view.ViewName);
        Assert.Contains("26 minutes", Assert.Single(model.Errors), StringComparison.Ordinal);
        Assert.Equal("John Smith", model.CustomerName);
        Assert.Equal("john@contoso.com", model.CustomerEmail);
        Assert.Equal("555-0100", model.CustomerPhone);
        Assert.Equal("My left knee.", model.Notes);
        Assert.Contains(model.Slots, candidate => candidate.Key == model.Start);
        Assert.Contains(await FindAsync(harness, type, Day, Day.AddDays(1)), candidate => candidate.StartUtc == slot);
    }

    /// <summary>
    /// An answer to the reCAPTCHA is good for one post, and the refused post used it. The page asks for another one, and the
    /// next try books with it.
    /// </summary>
    [Fact]
    public async Task ARefusedBooking_AsksForTheReCaptchaAgain_AndTheNextTryBooks()
    {
        // Arrange
        await using var harness = await CreateAsync(services => services
            .AddSingleton<ReCaptchaService>()
            .AddSingleton<IHttpContextAccessor, HttpContextAccessor>()
            .AddSingleton<IHttpClientFactory>(new OneUseReCaptcha())
            .Configure<ReCaptchaSettings>(settings =>
            {
                settings.SiteKey = "site";
                settings.SecretKey = "secret";
            }));
        var type = await AddSelfServiceTypeAsync(harness);
        var slot = await FindSlotAsync(harness, type);
        var limiter = new Mock<IAttemptLimiter>();

        limiter.SetupSequence(value => value.AcquireAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AttemptLimitResult(false, 0, TimeSpan.FromMinutes(1)))
            .ReturnsAsync(new AttemptLimitResult(true, 9, TimeSpan.Zero));

        // Act
        var refused = await PostAsync(harness, limiter.Object, type, slot, "203.0.113.7", reCaptchaAnswer: "first");
        var usedAnswer = await PostAsync(harness, limiter.Object, type, slot, "203.0.113.7", reCaptchaAnswer: "first");
        var newAnswer = await PostAsync(harness, limiter.Object, type, slot, "203.0.113.7", reCaptchaAnswer: "second");

        // Assert
        Assert.Equal(StatusCodes.Status429TooManyRequests, refused.Response.StatusCode);
        Assert.True(Assert.IsType<NewAppointmentViewModel>(Assert.IsType<ViewResult>(refused.Result).Model).ShowReCaptcha);
        Assert.IsType<ViewResult>(usedAnswer.Result);
        Assert.IsType<RedirectToRouteResult>(newAnswer.Result);
    }

    private static async Task<AppointmentType> AddSelfServiceTypeAsync(CalendarTestHarness harness)
    {
        var resource = await AddResourceAsync(harness, "Dr. Limit");

        return await AddTypeAsync(harness, [resource.ItemId], type =>
        {
            type.Slug = "consultation";
            type.AllowSelfService = true;
            type.DurationMinutes = 30;
            type.SlotIntervalMinutes = 30;
        });
    }

    private static async Task<DateTime> FindSlotAsync(CalendarTestHarness harness, AppointmentType type)
        => (await FindAsync(harness, type, Day, Day.AddDays(1)))[0].StartUtc;

    // The limiter with the policies the feature registers.
    private static DistributedAttemptLimiter CreateLimiter()
    {
        var services = new ServiceCollection();
        new SelfServiceStartup().ConfigureServices(services);

        return new DistributedAttemptLimiter(
            new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions())),
            new LocalLock(NullLogger<LocalLock>.Instance),
            new ShellSettings { Name = "Default" },
            new Clock(),
            services.BuildServiceProvider().GetRequiredService<IOptions<AttemptLimitOptions>>(),
            NullLogger<DistributedAttemptLimiter>.Instance);
    }

    // Posts a booking as a browser without any cookie of an earlier visit does, from an address and perhaps signed in.
    private static Task<(IActionResult Result, HttpResponse Response)> PostAsync(CalendarTestHarness harness, IAttemptLimiter limiter, AppointmentType type, DateTime startUtc, string address, string userName = null, string reCaptchaAnswer = null, Action<HttpRequest> configure = null)
        => harness.RunAsync(async services =>
        {
            var httpContext = new DefaultHttpContext { RequestServices = services };
            httpContext.Connection.RemoteIpAddress = address is null ? null : IPAddress.Parse(address);

            if (userName is not null)
            {
                httpContext.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userName), new Claim(ClaimTypes.Name, userName)], "Test"));
            }

            configure?.Invoke(httpContext.Request);

            if (reCaptchaAnswer is not null)
            {
                httpContext.Request.Headers["g-recaptcha-response"] = reCaptchaAnswer;
                services.GetRequiredService<IHttpContextAccessor>().HttpContext = httpContext;
            }

            var controller = ActivatorUtilities.CreateInstance<BookingPagesController>(
                services,
                ActivatorUtilities.CreateInstance<SchedulingPageService>(services),
                limiter,
                new SignedTokenService(new EphemeralDataProtectionProvider(), services.GetRequiredService<IClock>()),
                new SiteUrlGenerator(Mock.Of<ISiteService>(), new HttpContextAccessor(), Mock.Of<LinkGenerator>()),
                RecipeRoundTrip.Localizer<BookingPagesController>());

            controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
            controller.TempData = new TempDataDictionary(httpContext, Mock.Of<ITempDataProvider>());
            controller.Url = Mock.Of<IUrlHelper>();

            var result = await controller.BookPost(type.Slug, new NewAppointmentViewModel
            {
                Date = startUtc.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                Start = startUtc.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
                CustomerName = "John Smith",
                CustomerEmail = "john@contoso.com",
                CustomerPhone = "555-0100",
                Notes = "My left knee.",
            });

            return (result, httpContext.Response);
        });

    // Google's reCAPTCHA service, which takes each answer once.
    private sealed class OneUseReCaptcha : HttpMessageHandler, IHttpClientFactory
    {
        private readonly HashSet<string> _used = [];

        public HttpClient CreateClient(string name)
            => new(this, disposeHandler: false);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var isNew = _used.Add(await request.Content.ReadAsStringAsync(cancellationToken));

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(isNew ? """{"success":true}""" : """{"success":false}""", System.Text.Encoding.UTF8, "application/json"),
            };
        }
    }
}
