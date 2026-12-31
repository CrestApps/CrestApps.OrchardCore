using System.Net;
using CrestApps.OrchardCore.Bookings;
using CrestApps.OrchardCore.Bookings.Controllers;
using CrestApps.OrchardCore.Throttling;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Tests.Bookings;

/// <summary>
/// Anyone may join a waitlist with any e-mail address, so joining is held to an always-on limit per client, and a script
/// can't fill a date's waitlist. The limit is its own: counted with the checkouts a network starts, the joins of one busy
/// day kept the next person on that network from buying.
/// </summary>
public sealed class BookingWaitlistJoinLimitTests
{
    [Fact]
    public async Task Join_OverTheLimit_IsRefusedBeforeTheProductIsRead()
    {
        // Arrange
        var limiter = new Mock<IAttemptLimiter>();
        limiter.Setup(value => value.AcquireAsync(BookingsConstants.WaitlistJoinAttemptPolicy, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AttemptLimitResult(false, 0, TimeSpan.FromMinutes(30)));
        var contentManager = new Mock<IContentManager>();
        var httpContext = new DefaultHttpContext();
        httpContext.Connection.RemoteIpAddress = IPAddress.Parse("203.0.113.7");
        var controller = new BookingWaitlistController(null, contentManager.Object, null, null, null)
        {
            ControllerContext = new ControllerContext { HttpContext = httpContext },
        };

        // Act
        var result = await controller.Join("camp", "2026-07-06", 1, "Ann", "someone-else@example.com", null, null, null, null, limiter.Object);

        // Assert
        Assert.IsType<EmptyResult>(result);
        Assert.Equal(StatusCodes.Status429TooManyRequests, httpContext.Response.StatusCode);
        Assert.Equal("1800", httpContext.Response.Headers.RetryAfter);
        Assert.Empty(contentManager.Invocations);
    }

    [Fact]
    public void TheLimit_IsRegisteredByTheBookingsFeature()
    {
        // Arrange
        var services = new ServiceCollection();

        // Act
        new Startup().ConfigureServices(services);

        // Assert
        using var provider = services.BuildServiceProvider();
        var policy = provider.GetRequiredService<IOptions<AttemptLimitOptions>>().Value.Policies[BookingsConstants.WaitlistJoinAttemptPolicy];

        Assert.Equal((60, TimeSpan.FromHours(1)), (policy.PermitLimit, policy.Window));
    }
}
