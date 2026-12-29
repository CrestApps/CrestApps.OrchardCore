namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// An <see cref="IThemeProfileItemHandler"/> that does nothing, to override what a kind needs.
/// </summary>
public abstract class ThemeProfileItemHandlerBase : IThemeProfileItemHandler
{
    /// <inheritdoc />
    public virtual Task ListingAsync(ThemeProfileListingContext context)
        => Task.CompletedTask;

    /// <inheritdoc />
    public virtual Task ChangingAsync(ThemeProfileChangingContext context)
        => Task.CompletedTask;

    /// <inheritdoc />
    public virtual Task DeletingAsync(ThemeProfileChangingContext context)
        => Task.CompletedTask;

    /// <inheritdoc />
    public virtual Task PublishingAsync(ThemeProfilePublishingContext context)
        => Task.CompletedTask;

    /// <inheritdoc />
    public virtual Task PublishedAsync(ThemeProfilePublishedContext context)
        => Task.CompletedTask;
}
