using CrestApps.OrchardCore.ThemeDesigner.Models;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// The items a list of a profile is about to show.
/// </summary>
public sealed class ThemeProfileListingContext
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ThemeProfileListingContext"/> class.
    /// </summary>
    /// <param name="profile">Everything in the profile.</param>
    /// <param name="rows">The rows that are listed.</param>
    public ThemeProfileListingContext(ThemeProfileContent profile, IReadOnlyList<ThemeProfileItemRow> rows)
    {
        Profile = profile;
        Rows = rows;
    }

    /// <summary>
    /// Gets everything in the profile, also what isn't listed.
    /// </summary>
    public ThemeProfileContent Profile { get; }

    /// <summary>
    /// Gets the rows that are listed, of every kind. A handler sets <see cref="ThemeProfileItemRow.Order"/> of its own.
    /// </summary>
    public IReadOnlyList<ThemeProfileItemRow> Rows { get; }
}
