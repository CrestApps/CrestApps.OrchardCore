using CrestApps.OrchardCore.ThemeDesigner.Models;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// The items of a profile at one moment, to look up by name. It is read for every shape of every page, so the lookups
/// are built once.
/// </summary>
public sealed class ThemeProfileContent
{
    private readonly Dictionary<string, ThemeProfileItem> _byKey = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Initializes a new instance of the <see cref="ThemeProfileContent"/> class.
    /// </summary>
    /// <param name="items">The items.</param>
    public ThemeProfileContent(IEnumerable<ThemeProfileItem> items)
    {
        Items = items?.ToArray() ?? [];

        foreach (var item in Items)
        {
            _byKey[GetKey(item.Kind, item.Name)] = item;
        }

        HasTemplates = Items.Any(item => ThemeProfileItemKinds.IsTemplate(item.Kind));
    }

    /// <summary>
    /// Gets a profile without items.
    /// </summary>
    public static ThemeProfileContent Empty { get; } = new([]);

    /// <summary>
    /// Gets the items.
    /// </summary>
    public IReadOnlyList<ThemeProfileItem> Items { get; }

    /// <summary>
    /// Gets whether the profile has templates.
    /// </summary>
    public bool HasTemplates { get; }

    /// <summary>
    /// Gets the items of a kind.
    /// </summary>
    /// <param name="kind">The kind.</param>
    public IEnumerable<ThemeProfileItem> OfKind(string kind)
        => Items.Where(item => item.Kind == kind);

    /// <summary>
    /// Gets an item by its identifier, or <see langword="null"/>.
    /// </summary>
    /// <param name="itemId">The identifier.</param>
    public ThemeProfileItem FindById(string itemId)
        => string.IsNullOrEmpty(itemId) ? null : Items.FirstOrDefault(item => item.ItemId == itemId);

    /// <summary>
    /// Gets an item by its kind and name, or <see langword="null"/>. A stylesheet and a script can't share a name, so
    /// either kind finds both.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <param name="name">The name.</param>
    public ThemeProfileItem Find(string kind, string name)
        => string.IsNullOrEmpty(name) ? null : _byKey.GetValueOrDefault(GetKey(kind, name.Trim()));

    /// <summary>
    /// Gets a template, or <see langword="null"/>.
    /// </summary>
    /// <param name="scope">The side of the site.</param>
    /// <param name="name">The shape the template renders.</param>
    public ThemeProfileItem FindTemplate(ThemeDesignScope scope, string name)
        => Find(ThemeProfileItemKinds.GetTemplateKind(scope), name);

    /// <summary>
    /// Gets a stylesheet or script, or <see langword="null"/>.
    /// </summary>
    /// <param name="name">The name.</param>
    public ThemeProfileItem FindResource(string name)
        => Find(ThemeProfileItemKinds.Stylesheet, name);

    /// <summary>
    /// Gets what identifies an item on the site: items with the same key take each other's place.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <param name="name">The name.</param>
    public static string GetKey(string kind, string name)
        => $"{(ThemeProfileItemKinds.IsResource(kind) ? "SiteResource" : kind)}:{name}";
}
