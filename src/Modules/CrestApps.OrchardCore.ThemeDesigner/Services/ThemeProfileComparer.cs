using CrestApps.OrchardCore.SiteResources.Models;
using CrestApps.OrchardCore.ThemeDesigner.Models;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// Tells what is different between two states of a profile, or between two profiles.
/// </summary>
internal static class ThemeProfileComparer
{
    /// <summary>
    /// Gets what changes when <paramref name="after"/> takes the place of <paramref name="before"/>. The same item is
    /// found by its identifier, also after it was renamed, and in another profile by its name.
    /// </summary>
    /// <param name="before">What there is now.</param>
    /// <param name="after">What takes its place.</param>
    /// <param name="site">What the site has of its own, or <see langword="null"/> when that doesn't matter.</param>
    public static IReadOnlyList<ThemeProfileChange> Compare(ThemeProfileContent before, ThemeProfileContent after, ThemeProfileContent site = null)
    {
        var left = before.Items.ToList();
        var pairs = new List<(ThemeProfileItem Before, ThemeProfileItem After)>();

        foreach (var item in after.Items)
        {
            var match = left.Find(other => other.ItemId == item.ItemId);

            if (match is not null)
            {
                left.Remove(match);
            }

            pairs.Add((match, item));
        }

        for (var i = 0; i < pairs.Count; i++)
        {
            if (pairs[i].Before is not null)
            {
                continue;
            }

            var key = ThemeProfileContent.GetKey(pairs[i].After.Kind, pairs[i].After.Name);
            var match = left.Find(other => string.Equals(ThemeProfileContent.GetKey(other.Kind, other.Name), key, StringComparison.OrdinalIgnoreCase));

            if (match is not null)
            {
                left.Remove(match);
                pairs[i] = (match, pairs[i].After);
            }
        }

        return pairs
            .Where(pair => pair.Before?.GetFingerprint() != pair.After.GetFingerprint())
            .Select(pair => Create(pair.After, pair.Before is null ? ThemeDesignChangeStatus.Added : ThemeDesignChangeStatus.Changed, pair.Before, site))
            .Concat(left.Select(item => Create(item, ThemeDesignChangeStatus.Removed, item, site)))
            .OrderBy(change => change.Kind, StringComparer.Ordinal)
            .ThenBy(change => change.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static ThemeProfileChange Create(ThemeProfileItem item, ThemeDesignChangeStatus status, ThemeProfileItem before, ThemeProfileContent site)
    {
        var own = site?.Find(item.Kind, item.Name);

        // A stylesheet that was for one side and is for the other one now changes both. One that only leaves out the site's
        // own reaches whom that one reaches.
        ThemeProfileItem[] states = [.. new[] { item, before }.OfType<ThemeProfileItem>().Select(state => state.Hidden ? own ?? state : state)];

        return new()
        {
            ItemId = item.ItemId,
            Kind = item.Kind,
            Name = item.Name,
            Hidden = item.Hidden,
            WasHidden = before?.Hidden == true,
            Status = status,
            IsForVisitors = states.Any(IsForVisitors),
            IsForAdmin = states.Any(IsForAdmin),
            ReplacesSite = own is not null && !item.Hidden && status != ThemeDesignChangeStatus.Removed,
        };
    }

    /// <summary>
    /// Gets whether an item is for the admin's pages.
    /// </summary>
    /// <param name="item">The item.</param>
    internal static bool IsForAdmin(ThemeProfileItem item)
        => item.Kind == ThemeProfileItemKinds.AdminTemplate ||
            (ThemeProfileItemKinds.IsResource(item.Kind) && item.Resource?.Target is null or SiteResourceTarget.Admin or SiteResourceTarget.Everywhere);

    private static bool IsForVisitors(ThemeProfileItem item)
        => item.Kind != ThemeProfileItemKinds.AdminTemplate &&
            (!ThemeProfileItemKinds.IsResource(item.Kind) || item.Resource?.Target is null or SiteResourceTarget.Frontend or SiteResourceTarget.Everywhere);
}
