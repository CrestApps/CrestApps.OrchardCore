using OrchardCore.ContentManagement.Handlers;
using OrchardCore.Environment.Cache;

namespace CrestApps.OrchardCore.Seo.LlmsTxt;

/// <summary>
/// Empties the <c>llms.txt</c> cache when a content item is published, unpublished or removed, at the end of the
/// request, so agents get the change at once.
/// </summary>
internal sealed class LlmsTxtCacheContentHandler : ContentHandlerBase
{
    private readonly ISignal _signal;

    /// <summary>
    /// Initializes a new instance of the <see cref="LlmsTxtCacheContentHandler"/> class.
    /// </summary>
    /// <param name="signal">The signal that empties the cache.</param>
    public LlmsTxtCacheContentHandler(ISignal signal)
    {
        _signal = signal;
    }

    /// <inheritdoc/>
    public override Task PublishedAsync(PublishContentContext context)
        => SignalAsync();

    /// <inheritdoc/>
    public override Task UnpublishedAsync(PublishContentContext context)
        => SignalAsync();

    /// <inheritdoc/>
    public override Task RemovedAsync(RemoveContentContext context)
        => SignalAsync();

    private Task SignalAsync()
    {
        _signal.DeferredSignalToken(LlmsTxtService.CacheSignal);

        return Task.CompletedTask;
    }
}
