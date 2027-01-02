namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// An <see cref="IThemeProfileItemHandler"/> that does nothing, to override what a kind needs.
/// </summary>
public abstract class ThemeProfileItemHandlerBase : IThemeProfileItemHandler
{
    /// <inheritdoc />
    public virtual Task ListingAsync(ThemeProfileListingContext context, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <inheritdoc />
    public virtual Task ChangingAsync(ThemeProfileChangingContext context, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <inheritdoc />
    public virtual Task DeletingAsync(ThemeProfileChangingContext context, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <inheritdoc />
    public virtual Task PublishingAsync(ThemeProfilePublishingContext context, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <inheritdoc />
    public virtual Task PublishedAsync(ThemeProfilePublishedContext context, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}
