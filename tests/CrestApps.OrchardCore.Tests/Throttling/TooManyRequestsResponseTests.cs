using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Core.Throttling;
using Microsoft.AspNetCore.Http;

namespace CrestApps.OrchardCore.Tests.Throttling;

/// <summary>
/// How a refusal by a limit reads: the minutes a page tells a person to wait, and the JSON a script gets.
/// </summary>
public sealed class TooManyRequestsResponseTests
{
    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 1)]
    [InlineData(60, 1)]
    [InlineData(61, 2)]
    [InlineData(3600, 60)]
    public void GetMinutesToWait_RoundsUp_AndIsNeverNone(int seconds, int expected)
    {
        // Act
        var minutes = ThrottlingServiceCollectionExtensions.GetMinutesToWait(TimeSpan.FromSeconds(seconds));

        // Assert
        Assert.Equal(expected, minutes);
    }

    [Fact]
    public async Task WriteTooManyRequestsAsync_WithAMessage_KeepsEveryFieldOfTheUsualAnswer()
    {
        // Act
        var (_, usual) = await WriteAsync(context => ThrottlingServiceCollectionExtensions.WriteTooManyRequestsAsync(context, TimeSpan.FromMinutes(30), TestContext.Current.CancellationToken));
        var (response, answer) = await WriteAsync(context => ThrottlingServiceCollectionExtensions.WriteTooManyRequestsAsync(context, TimeSpan.FromMinutes(30), "Try again in 30 minutes.", TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal(StatusCodes.Status429TooManyRequests, response.StatusCode);
        Assert.Equal("1800", response.Headers.RetryAfter);
        Assert.Equal("application/problem+json", response.ContentType);
        Assert.Equal(usual.Select(field => field.Key), answer.Select(field => field.Key));
        Assert.Equal("Too many attempts. Wait a moment, then try again.", (string)usual["errorMessage"]);
        Assert.Equal("Try again in 30 minutes.", (string)answer["detail"]);
        Assert.Equal("Try again in 30 minutes.", (string)answer["errorMessage"]);
        Assert.Equal(1800, (int)answer["retryAfter"]);
    }

    private static async Task<(HttpResponse Response, JsonObject Body)> WriteAsync(Func<HttpContext, Task> write)
    {
        var httpContext = new DefaultHttpContext();
        using var body = new MemoryStream();
        httpContext.Response.Body = body;

        await write(httpContext);

        body.Position = 0;

        return (httpContext.Response, (await JsonNode.ParseAsync(body, cancellationToken: TestContext.Current.CancellationToken)).AsObject());
    }
}
