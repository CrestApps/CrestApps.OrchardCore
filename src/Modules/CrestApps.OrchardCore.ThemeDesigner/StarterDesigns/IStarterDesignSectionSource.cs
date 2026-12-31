using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;

namespace CrestApps.OrchardCore.ThemeDesigner.StarterDesigns;

/// <summary>
/// Tells what of the site's content the sections of a home page can show.
/// </summary>
internal interface IStarterDesignSectionSource
{
    /// <summary>
    /// Lists the content types a section can show, by name, with what each is called.
    /// </summary>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<IReadOnlyDictionary<string, string>> ListTypesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Chooses sections from the lists of the site that have a page and items.
    /// </summary>
    /// <param name="max">The most sections.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<List<ThemeStarterDesignSection>> ChooseAsync(int max, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets which items of a type a section shows best.
    /// </summary>
    /// <param name="contentType">The type.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<ThemeStarterDesignSectionOrder> GetOrderAsync(string contentType, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads the dates of the items of a type, drafts included.
    /// </summary>
    /// <param name="contentType">The type.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<StarterDesignDates> ReadDatesAsync(string contentType, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists what the page of a list holds, such as the drinks of the menu page.
    /// </summary>
    /// <param name="contentType">The content type of a section.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The content types a section can show, or none when the type is no list, or one the site has several items of, such as
    /// courses with their lessons.</returns>
    Task<IReadOnlyList<string>> ListHeldTypesAsync(string contentType, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists prices that are only a number, of items the user may see, drafts included.
    /// </summary>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<IReadOnlyList<ThemeStarterDesignPrice>> ListPricesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Counts the widgets the site has of its own in a zone.
    /// </summary>
    /// <param name="zone">The zone.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<int> CountWidgetsAsync(string zone, CancellationToken cancellationToken = default);
}
