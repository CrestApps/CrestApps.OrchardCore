using CrestApps.OrchardCore.ThemeDesigner.Models;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// Brings starter designs. A module that keeps them in a folder adds the folder to
/// <see cref="ThemeStarterDesignOptions"/> instead of implementing this.
/// </summary>
public interface IThemeStarterDesignProvider
{
    /// <summary>
    /// Gets the designs. They are only read, never changed.
    /// </summary>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<IReadOnlyList<ThemeStarterDesign>> GetDesignsAsync(CancellationToken cancellationToken = default);
}
