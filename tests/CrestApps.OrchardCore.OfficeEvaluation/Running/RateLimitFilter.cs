using System.Net;
using System.Net.Http.Headers;
using Microsoft.Extensions.Http;

namespace CrestApps.OrchardCore.OfficeEvaluation.Running;

/// <summary>
/// Waits when the provider of the model says that it was asked too much, and sends the request again. How much an account may
/// ask in a minute says nothing about the assistant.
/// </summary>
internal sealed class RateLimitFilter(RunRecorder recorder, TimeProvider timeProvider) : IHttpMessageHandlerBuilderFilter
{
    // A provider that wants a longer wait has a limit for the day, or no credit.
    private static readonly TimeSpan _longestWait = TimeSpan.FromMinutes(1.5);
    private static readonly TimeSpan _shortestWait = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan _usualWait = TimeSpan.FromSeconds(10);

    // A limit that is still there after this does not go away by waiting, whatever the provider says.
    private static readonly TimeSpan _longestWaitInAll = TimeSpan.FromMinutes(10);

    // An account without credit gets the same answer as one that asks too much, only without a time to wait.
    private const int MostTriesWithoutATime = 6;

    /// <inheritdoc/>
    public Action<HttpMessageHandlerBuilder> Configure(Action<HttpMessageHandlerBuilder> next)
        => builder =>
        {
            next(builder);
            builder.AdditionalHandlers.Add(new WaitingHandler(recorder, timeProvider));
        };

    private sealed class WaitingHandler(RunRecorder recorder, TimeProvider timeProvider) : DelegatingHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Content is not null)
            {
                // It may be sent more than once.
                await request.Content.LoadIntoBufferAsync(cancellationToken);
            }

            var waited = TimeSpan.Zero;
            var triesWithoutATime = 0;

            while (true)
            {
                var response = await base.SendAsync(request, cancellationToken);

                if (response.StatusCode != HttpStatusCode.TooManyRequests)
                {
                    return response;
                }

                triesWithoutATime += response.Headers.RetryAfter is null ? 1 : 0;

                if (GetWait(response.Headers) is not { } wait || waited + wait > _longestWaitInAll || triesWithoutATime >= MostTriesWithoutATime)
                {
                    // The client of the provider would wait for that long.
                    response.Headers.Remove("Retry-After");
                    response.Headers.Remove("Retry-After-Ms");

                    return response;
                }

                response.Dispose();

                waited += wait;

                using (recorder.Wait(wait))
                {
                    using var timer = new PeriodicTimer(wait, timeProvider);

                    await timer.WaitForNextTickAsync(cancellationToken);
                }
            }
        }

        private TimeSpan? GetWait(HttpResponseHeaders headers)
        {
            var wait = headers.RetryAfter switch
            {
                { Delta: { } delta } => delta,
                { Date: { } date } => date - timeProvider.GetUtcNow(),
                _ => _usualWait,
            };

            return wait > _longestWait ? null : wait < _shortestWait ? _shortestWait : wait;
        }
    }
}
