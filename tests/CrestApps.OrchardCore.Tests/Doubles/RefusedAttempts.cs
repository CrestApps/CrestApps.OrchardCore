using CrestApps.OrchardCore.Throttling;
using Microsoft.AspNetCore.Http;
using Moq;

namespace CrestApps.OrchardCore.Tests.Doubles;

/// <summary>
/// A limiter that refuses every attempt for half an hour, and what a page that says so answers with.
/// </summary>
internal static class RefusedAttempts
{
    /// <summary>
    /// The minutes the limiter tells to wait.
    /// </summary>
    public const int Minutes = 30;

    /// <summary>
    /// Creates the limiter.
    /// </summary>
    public static IAttemptLimiter CreateLimiter()
        => Mock.Of<IAttemptLimiter>(limiter => limiter.AcquireAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()) == Task.FromResult(new AttemptLimitResult(false, 0, TimeSpan.FromMinutes(Minutes))));

    /// <summary>
    /// Creates the request of a visitor with a public address, which every limit counts.
    /// </summary>
    /// <param name="services">The request's services.</param>
    public static DefaultHttpContext CreateRequest(IServiceProvider services = null)
    {
        var httpContext = new DefaultHttpContext { RequestServices = services };
        httpContext.Connection.RemoteIpAddress = System.Net.IPAddress.Parse("203.0.113.7");

        return httpContext;
    }

    /// <summary>
    /// Checks that a page's answer still says it was refused, and for how long.
    /// </summary>
    /// <param name="httpContext">The request.</param>
    public static void AssertRefused(HttpContext httpContext)
    {
        Assert.Equal(StatusCodes.Status429TooManyRequests, httpContext.Response.StatusCode);
        Assert.Equal("1800", httpContext.Response.Headers.RetryAfter);
    }
}
