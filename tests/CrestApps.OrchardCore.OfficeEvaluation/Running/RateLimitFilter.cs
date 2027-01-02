using System.Net;
using System.Net.Http.Headers;
using Microsoft.Extensions.Http;

namespace CrestApps.OrchardCore.OfficeEvaluation.Running;

/// <summary>
/// Waits when the provider of the model says that it was asked too much, and sends the request again. How much an account may
/// ask in a minute says nothing about the assistant.
/// </summary>
internal sealed class RateLimitFilter(RunRecorder recorder) : IHttpMessageHandlerBuilderFilter
{
    // A provider that wants a longer wait has a limit for the day, or no credit.
    private static readonly TimeSpan _longestWait = TimeSpan.FromMinutes(1.5);
    private static readonly TimeSpan _shortestWait = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan _usualWait = TimeSpan.FromSeconds(10);

    /// <inheritdoc/>
    public Action<HttpMessageHandlerBuilder> Configure(Action<HttpMessageHandlerBuilder> next)
        => builder =>
        {
            next(builder);
            builder.AdditionalHandlers.Add(new WaitingHandler(recorder));
        };

    private sealed class WaitingHandler(RunRecorder recorder) : DelegatingHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Content is not null)
            {
                // It may be sent more than once.
                await request.Content.LoadIntoBufferAsync(cancellationToken);
            }

            while (true)
            {
                var response = await base.SendAsync(request, cancellationToken);

                if (response.StatusCode != HttpStatusCode.TooManyRequests)
                {
                    return response;
                }

                if (GetWait(response.Headers) is not { } wait)
                {
                    // The client of the provider would wait for that long.
                    response.Headers.Remove("Retry-After");
                    response.Headers.Remove("Retry-After-Ms");

                    return response;
                }

                response.Dispose();

                using (recorder.Wait())
                {
                    using var timer = new PeriodicTimer(wait);

                    await timer.WaitForNextTickAsync(cancellationToken);
                }
            }
        }

        private static TimeSpan? GetWait(HttpResponseHeaders headers)
        {
            var wait = headers.RetryAfter switch
            {
                { Delta: { } delta } => delta,
                { Date: { } date } => date - TimeProvider.System.GetUtcNow(),
                _ => _usualWait,
            };

            return wait > _longestWait ? null : wait < _shortestWait ? _shortestWait : wait;
        }
    }
}
