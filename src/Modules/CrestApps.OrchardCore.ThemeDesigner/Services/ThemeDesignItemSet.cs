using CrestApps.OrchardCore.SiteResources.Models;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using OrchardCore.ResourceManagement;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// The templates and site resources of the site at one moment: as they are live, or as they would be with some changes.
/// </summary>
internal sealed class ThemeDesignItemSet
{
    private readonly Dictionary<string, ThemeDesignSnapshot> _items;

    public ThemeDesignItemSet(IEnumerable<ThemeDesignSnapshot> items)
    {
        _items = new Dictionary<string, ThemeDesignSnapshot>(StringComparer.OrdinalIgnoreCase);

        foreach (var item in items)
        {
            _items[item.Key] = item;
        }
    }

    public IEnumerable<ThemeDesignSnapshot> Items => _items.Values;

    public IEnumerable<SiteResource> Resources
        => _items.Values.Where(item => item.Resource is not null).Select(item => item.Resource);

    /// <summary>
    /// Gets an item, or a snapshot that says nothing is there.
    /// </summary>
    public ThemeDesignSnapshot Get(ThemeDesignChangeKind kind, string name)
        => _items.TryGetValue(ThemeDesignChange.GetKey(kind, name), out var item) ? item : ThemeDesignSnapshot.Nothing(kind, name);

    /// <summary>
    /// Gets the items as they would be with <paramref name="changes"/>.
    /// </summary>
    public ThemeDesignItemSet With(params IEnumerable<ThemeDesignSnapshot> changes)
    {
        var after = new ThemeDesignItemSet(_items.Values);

        foreach (var change in changes)
        {
            if (change.Removed)
            {
                after._items.Remove(change.Key);
            }
            else
            {
                after._items[change.Key] = change;
            }
        }

        return after;
    }

    /// <summary>
    /// Gets the templates that ask for a stylesheet or script nothing defines.
    /// </summary>
    public IReadOnlyList<ThemeDesignBrokenTemplate> GetBrokenTemplates(IResourceManager resourceManager, bool includeAdminTemplates)
    {
        var isDefined = ThemeResourceTags.CreateLookup(resourceManager, Resources);

        return _items.Values
            .Where(item => item.Kind == ThemeDesignChangeKind.SiteTemplate || (includeAdminTemplates && item.Kind == ThemeDesignChangeKind.AdminTemplate))
            .SelectMany(item => ThemeResourceTags.GetUndefined(item.Content, isDefined).Select(tag => new ThemeDesignBrokenTemplate(item, tag)))
            .ToArray();
    }

    /// <summary>
    /// Gets the templates that would fail because of <paramref name="changes"/>: the changed ones that ask for something
    /// nothing defines, and the others that would start to. A template that fails already isn't blamed on them.
    /// </summary>
    public IReadOnlyList<ThemeDesignBrokenTemplate> GetTemplatesBrokenBy(IReadOnlyCollection<ThemeDesignSnapshot> changes, IResourceManager resourceManager, bool includeAdminTemplates)
    {
        var broken = With(changes).GetBrokenTemplates(resourceManager, includeAdminTemplates);

        if (broken.Count == 0)
        {
            return broken;
        }

        var before = GetBrokenTemplates(resourceManager, includeAdminTemplates);

        return broken
            .Where(entry => changes.Any(change => string.Equals(change.Key, entry.Template.Key, StringComparison.OrdinalIgnoreCase)) || !before.Any(entry.IsSameAs))
            .ToArray();
    }
}
