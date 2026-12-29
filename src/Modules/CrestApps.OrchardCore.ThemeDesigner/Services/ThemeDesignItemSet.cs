using CrestApps.OrchardCore.SiteResources.Models;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using OrchardCore.ResourceManagement;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// The templates, stylesheets and scripts pages get while the site shows a profile: the profile's, and what the site has
/// of its own where the profile has nothing.
/// </summary>
internal sealed class ThemeDesignItemSet
{
    private readonly Dictionary<string, ThemeProfileItem> _items = new(StringComparer.OrdinalIgnoreCase);

    public ThemeDesignItemSet(ThemeProfileContent site, ThemeProfileContent profile)
    {
        foreach (var item in site.Items)
        {
            _items[ThemeProfileContent.GetKey(item.Kind, item.Name)] = item;
        }

        foreach (var item in profile.Items)
        {
            var key = ThemeProfileContent.GetKey(item.Kind, item.Name);

            if (item.Hidden)
            {
                _items.Remove(key);
            }
            else
            {
                _items[key] = item;
            }
        }
    }

    /// <summary>
    /// Gets the stylesheets and scripts.
    /// </summary>
    public IEnumerable<SiteResource> Resources
        => _items.Values.Where(item => item.Resource is not null).Select(item => item.Resource);

    /// <summary>
    /// Gets the templates that ask for a stylesheet or script nothing defines.
    /// </summary>
    public IReadOnlyList<ThemeDesignBrokenTemplate> GetBrokenTemplates(IResourceManager resourceManager)
    {
        var isDefined = ThemeResourceTags.CreateLookup(resourceManager, Resources);

        return _items.Values
            .Where(item => ThemeProfileItemKinds.IsTemplate(item.Kind))
            .SelectMany(item => ThemeResourceTags.GetUndefined(item.Content, isDefined).Select(tag => new ThemeDesignBrokenTemplate(item, tag)))
            .ToArray();
    }

    /// <summary>
    /// Gets the templates that fail here and in none of <paramref name="before"/>, and the changed ones that fail. A
    /// template that fails already isn't blamed on the change.
    /// </summary>
    /// <param name="before">The items before the change, and any others that show already.</param>
    /// <param name="changed">The items the change adds or replaces.</param>
    /// <param name="resourceManager">The resource manager.</param>
    public IReadOnlyList<ThemeDesignBrokenTemplate> GetTemplatesBrokenSince(IEnumerable<ThemeDesignItemSet> before, IEnumerable<ThemeProfileItem> changed, IResourceManager resourceManager)
    {
        var broken = GetBrokenTemplates(resourceManager);

        if (broken.Count == 0)
        {
            return broken;
        }

        var brokenBefore = before.SelectMany(items => items.GetBrokenTemplates(resourceManager)).ToArray();
        var changedKeys = changed.Select(item => ThemeProfileContent.GetKey(item.Kind, item.Name)).ToHashSet(StringComparer.OrdinalIgnoreCase);

        return broken
            .Where(entry => changedKeys.Contains(entry.Key) || !brokenBefore.Any(entry.IsSameAs))
            .ToArray();
    }
}
