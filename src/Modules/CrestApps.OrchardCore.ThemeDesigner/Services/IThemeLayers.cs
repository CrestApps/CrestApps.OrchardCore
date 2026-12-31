using OrchardCore.Layers.Models;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// Lists and changes the site's layers, for the pages that manage them.
/// </summary>
public interface IThemeLayers
{
    /// <summary>
    /// Lists a page of the layers by name.
    /// </summary>
    /// <param name="search">Text the name or description must contain, or <see langword="null"/> for all.</param>
    /// <param name="skip">How many to skip.</param>
    /// <param name="take">How many to return at most.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<ThemeListPage<ThemeLayer>> ListPageAsync(string search, int skip, int take, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets a layer with what uses it, or <see langword="null"/> when the site has none by that name.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<ThemeLayer> FindAsync(string name, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets a layer to edit its conditions. The rule editor finds one by its identifier, which those that came with a recipe
    /// may lack, so they get it first.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<ThemeLayer> FindToEditAsync(string name, CancellationToken cancellationToken = default);

    /// <summary>
    /// Adds a layer without conditions, whose widgets never show until it has some.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="description">What the layer is for.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<ThemeDesignResult> AddAsync(string name, string description, CancellationToken cancellationToken = default);

    /// <summary>
    /// Changes a layer.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="change">Changes the layer, and says whether it could.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The outcome, or <see langword="null"/> when there is no such layer or it couldn't be changed.</returns>
    Task<ThemeDesignResult> ChangeAsync(string name, Func<Layer, bool> change, CancellationToken cancellationToken = default);

    /// <inheritdoc cref="ChangeAsync(string, Func{Layer, bool}, CancellationToken)" />
    Task<ThemeDesignResult> ChangeAsync(string name, Func<Layer, Task<bool>> change, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes a layer, unless a widget is in it: one of a profile as it is saved or as it is published, or one of the
    /// site.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The outcome, or <see langword="null"/> when there is no such layer.</returns>
    Task<ThemeDesignResult> DeleteAsync(string name, CancellationToken cancellationToken = default);
}
