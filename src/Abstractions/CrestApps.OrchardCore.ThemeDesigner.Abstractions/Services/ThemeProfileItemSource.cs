using Microsoft.Extensions.Localization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// A kind of item a profile can hold, as the 'Add' dialog offers it. Register one with
/// <see cref="ThemeProfileItemOptions.AddSource"/>, give it an editor with a display driver for
/// <see cref="Models.ThemeProfileItem"/>, and its rules with an <see cref="IThemeProfileItemHandler"/>.
/// </summary>
public sealed class ThemeProfileItemSource
{
    internal ThemeProfileItemSource(string name)
    {
        Name = name;
    }

    /// <summary>
    /// Gets the name of the kind, kept in every item.
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// Gets or sets what a person calls one item, such as "Front-end template".
    /// </summary>
    public LocalizedString DisplayName { get; set; }

    /// <summary>
    /// Gets or sets what a person calls several, such as "Front-end templates".
    /// </summary>
    public LocalizedString PluralName { get; set; }

    /// <summary>
    /// Gets or sets what the kind is for, shown in the 'Add' dialog.
    /// </summary>
    public LocalizedString Description { get; set; }

    /// <summary>
    /// Gets or sets the CSS classes of the icon.
    /// </summary>
    public string Icon { get; set; } = "fa-solid fa-puzzle-piece";

    /// <summary>
    /// Gets or sets the order in the 'Add' dialog, smallest first.
    /// </summary>
    public int Order { get; set; } = 100;

    /// <summary>
    /// Gets or sets the permissions someone needs, all of them, to change items of the kind.
    /// </summary>
    public IReadOnlyList<Permission> Permissions { get; set; } = [];

    /// <summary>
    /// Gets or sets whether a profile can hold only one item of the kind by each name.
    /// </summary>
    public bool HasUniqueNames { get; set; } = true;

    /// <summary>
    /// Gets or sets whether an item is edited in steps that are saved one by one, such as the conditions of a layer. Its
    /// editor opens again once it is added, for the next step, and only changes what it shows, so saving it keeps what
    /// the other steps changed since it was opened.
    /// </summary>
    public bool IsEditedInSteps { get; set; }
}
