using System.Net;
using System.Net.Http.Headers;
using CrestApps.OrchardCore.OfficeEvaluation.Running;
using Microsoft.Extensions.Http;

namespace CrestApps.OrchardCore.OfficeEvaluation.Tests;

public sealed class RateLimitFilterTests
{
    [Theory]
    // Without a time to wait, which an account without credit gets too, it gives up soon: five waits of ten seconds.
    [InlineData(null, 6, 50)]
    // With one, as long as all the waits together are not too long.
    [InlineData(60, 11, 600)]
    // A limit for the day is no reason to wait.
    [InlineData(86_400, 1, 0)]
    public async Task LimitThatStays_IsGivenBack(int? retryAfter, int requests, int waited)
    {
        var recorder = new RunRecorder();
        var waits = new List<TimeSpan>();
        var provider = new Provider(retryAfter);
        recorder.WaitStarted = waits.Add;

        using var client = new HttpClient(Build(provider, recorder));
        using var response = await client.GetAsync("http://localhost/", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        Assert.Null(response.Headers.RetryAfter);
        Assert.Equal(requests, provider.Requests);
        Assert.Equal(waited, waits.Sum(wait => wait.TotalSeconds));
    }

    private static HttpMessageHandler Build(HttpMessageHandler provider, RunRecorder recorder)
    {
        var builder = new Builder { PrimaryHandler = provider };
        new RateLimitFilter(recorder, new HurriedTime()).Configure(_ => { })(builder);

        return builder.Build();
    }

    private sealed class Builder : HttpMessageHandlerBuilder
    {
        public override string Name { get; set; }

        public override HttpMessageHandler PrimaryHandler { get; set; }

        public override IList<DelegatingHandler> AdditionalHandlers { get; } = [];

        public override HttpMessageHandler Build()
            => CreateHandlerPipeline(PrimaryHandler, AdditionalHandlers);
    }

    private sealed class Provider(int? retryAfter) : HttpMessageHandler
    {
        public int Requests { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests++;

            var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
            response.Headers.RetryAfter = retryAfter is { } seconds ? new RetryConditionHeaderValue(TimeSpan.FromSeconds(seconds)) : null;

            return Task.FromResult(response);
        }
    }

    private sealed class HurriedTime : TimeProvider
    {
        public override ITimer CreateTimer(TimerCallback callback, object state, TimeSpan dueTime, TimeSpan period)
            => System.CreateTimer(callback, state, dueTime == Timeout.InfiniteTimeSpan ? dueTime : TimeSpan.FromMilliseconds(1), period);
    }
}
