namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// The rules of a kind of item: what is wrong with it when it is saved or published, and what happens when the site
/// starts or stops showing it. Handlers get the items of every kind and look at their own.
/// </summary>
public interface IThemeProfileItemHandler
{
    /// <summary>
    /// Puts the items of a list in an order that says more than their names do.
    /// </summary>
    /// <param name="context">The items.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task ListingAsync(ThemeProfileListingContext context, CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks a change to a profile before it is saved, and completes the changed items, such as minifying them.
    /// </summary>
    /// <param name="context">The change.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task ChangingAsync(ThemeProfileChangingContext context, CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks a profile before it is deleted with all its items. The site doesn't show it, so nothing visitors see changes.
    /// </summary>
    /// <param name="context">The change, which leaves nothing.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task DeletingAsync(ThemeProfileChangingContext context, CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks a profile before it is published, whole.
    /// </summary>
    /// <param name="context">What the site shows and what it is about to show.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task PublishingAsync(ThemeProfilePublishingContext context, CancellationToken cancellationToken = default);

    /// <summary>
    /// Runs after the site changed to another profile, to another version of one, or to none.
    /// </summary>
    /// <param name="context">What the site showed and what it shows now.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task PublishedAsync(ThemeProfilePublishedContext context, CancellationToken cancellationToken = default);
}
