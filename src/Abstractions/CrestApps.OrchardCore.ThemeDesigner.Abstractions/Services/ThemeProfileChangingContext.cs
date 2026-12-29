using CrestApps.OrchardCore.ThemeDesigner.Models;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// A change to a profile that is about to be saved.
/// </summary>
public sealed class ThemeProfileChangingContext
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ThemeProfileChangingContext"/> class.
    /// </summary>
    /// <param name="before">The profile as it is.</param>
    /// <param name="after">The profile as it would be.</param>
    /// <param name="changed">The items the change adds or replaces.</param>
    public ThemeProfileChangingContext(ThemeProfileContent before, ThemeProfileContent after, IReadOnlyList<ThemeProfileItem> changed)
    {
        Before = before;
        After = after;
        Changed = changed;
    }

    /// <summary>
    /// Gets the profile as it is.
    /// </summary>
    public ThemeProfileContent Before { get; }

    /// <summary>
    /// Gets the profile as it would be.
    /// </summary>
    public ThemeProfileContent After { get; }

    /// <summary>
    /// Gets the items the change adds or replaces, which a handler may complete. It is empty when items are only removed.
    /// </summary>
    public IReadOnlyList<ThemeProfileItem> Changed { get; }

    /// <summary>
    /// Gets why the change can't be made. The change is only saved when it stays empty.
    /// </summary>
    public List<string> Errors { get; } = [];

    /// <summary>
    /// Gets whether the change is made for the signed-in user, whose permissions count. It isn't when a recipe makes it.
    /// </summary>
    public bool ChecksPermissions { get; init; } = true;

    /// <summary>
    /// Gets where the change comes from. An item that is taken back as it was may name something that is gone since, which a
    /// handler can let pass, while someone who saves it can choose something else.
    /// </summary>
    public ThemeProfileItemVersionSource Source { get; init; }
}
