using CrestApps.Core.Models;
using CrestApps.Core.Services;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Core.Services;

/// <summary>
/// Builds drop-downs from the small catalogs people keep in the settings, such as ticket desks, work roles and time stages.
/// Use a picker instead for records that grow with the business, such as accounts, projects and tickets.
/// </summary>
public static class CatalogSelectListExtensions
{
    /// <summary>
    /// Lists the records of a catalog as the choices of a drop-down. The chosen record stays a choice even when it is no
    /// longer offered, so saving the form never changes it by itself.
    /// </summary>
    /// <typeparam name="T">The type of record.</typeparam>
    /// <param name="catalog">The catalog.</param>
    /// <param name="text">The text of a record.</param>
    /// <param name="selected">The value of the record chosen now, if any.</param>
    /// <param name="isOffered">Whether a record can be chosen; every record can when <see langword="null"/>.</param>
    /// <param name="order">What the records are ordered by before their text, such as their position.</param>
    /// <param name="value">The value of a record in the drop-down: its id when <see langword="null"/>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The choices, in order.</returns>
    public static async Task<List<SelectListItem>> GetSelectListAsync<T>(
        this ICatalog<T> catalog,
        Func<T, string> text,
        string selected = null,
        Func<T, bool> isOffered = null,
        Func<T, int> order = null,
        Func<T, string> value = null,
        CancellationToken cancellationToken = default)
        where T : CatalogItem
        => ToSelectList(await catalog.GetAllAsync(cancellationToken), text, selected, isOffered, order, value);

    /// <summary>
    /// Lists the records of a catalog manager as the choices of a drop-down. The chosen record stays a choice even when it is no
    /// longer offered, so saving the form never changes it by itself.
    /// </summary>
    /// <typeparam name="T">The type of record.</typeparam>
    /// <param name="catalog">The catalog manager.</param>
    /// <param name="text">The text of a record.</param>
    /// <param name="selected">The value of the record chosen now, if any.</param>
    /// <param name="isOffered">Whether a record can be chosen; every record can when <see langword="null"/>.</param>
    /// <param name="order">What the records are ordered by before their text, such as their position.</param>
    /// <param name="value">The value of a record in the drop-down: its id when <see langword="null"/>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The choices, in order.</returns>
    public static async Task<List<SelectListItem>> GetSelectListAsync<T>(
        this ICatalogManager<T> catalog,
        Func<T, string> text,
        string selected = null,
        Func<T, bool> isOffered = null,
        Func<T, int> order = null,
        Func<T, string> value = null,
        CancellationToken cancellationToken = default)
        where T : CatalogItem
        => ToSelectList(await catalog.GetAllAsync(cancellationToken), text, selected, isOffered, order, value);

    /// <summary>
    /// Builds the choices of a drop-down from records. See the overloads that read a catalog.
    /// </summary>
    /// <typeparam name="T">The type of record.</typeparam>
    /// <param name="records">The records.</param>
    /// <param name="text">The text of a record.</param>
    /// <param name="selected">The value of the record chosen now, if any.</param>
    /// <param name="isOffered">Whether a record can be chosen; every record can when <see langword="null"/>.</param>
    /// <param name="order">What the records are ordered by before their text, such as their position.</param>
    /// <param name="value">The value of a record in the drop-down: its id when <see langword="null"/>.</param>
    /// <returns>The choices, in order.</returns>
    public static List<SelectListItem> ToSelectList<T>(
        this IEnumerable<T> records,
        Func<T, string> text,
        string selected = null,
        Func<T, bool> isOffered = null,
        Func<T, int> order = null,
        Func<T, string> value = null)
        where T : CatalogItem
    {
        ArgumentNullException.ThrowIfNull(text);

        var idOf = value ?? (record => record.ItemId);

        bool IsSelected(T record)
            => !string.IsNullOrEmpty(selected) && string.Equals(idOf(record), selected, StringComparison.OrdinalIgnoreCase);

        return [.. (records ?? [])
            .Where(record => isOffered is null || isOffered(record) || IsSelected(record))
            .OrderBy(record => order is null ? 0 : order(record))
            .ThenBy(text, StringComparer.CurrentCultureIgnoreCase)
            .Select(record => new SelectListItem(text(record), idOf(record), IsSelected(record)))];
    }
}
