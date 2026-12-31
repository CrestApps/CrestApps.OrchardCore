using CrestApps.OrchardCore.Subscriptions.Core.Models;
using CrestApps.OrchardCore.Subscriptions.Models;

namespace CrestApps.OrchardCore.Subscriptions.Core.Services;

/// <summary>
/// Keeps an existing store working when the onboarding rules arrive. Buyers used to be able to choose any prefix and
/// any domain; new sites now default to neither. A store that already sold sites with domains of their own, or with a
/// prefix other than the site's name, keeps offering them; domains only once the store lists its own host names.
/// </summary>
public static class SubscriptionOnboardingUpgrade
{
    /// <summary>
    /// Returns what a provisioning job shows the store sold; nothing unless its site was completed.
    /// </summary>
    /// <param name="job">The provisioning job.</param>
    /// <returns>What the site was sold with.</returns>
    public static SoldSiteAddresses GetSoldAddresses(TenantProvisioningJob job)
    {
        ArgumentNullException.ThrowIfNull(job);

        if (job.Status != TenantProvisioningStatus.Succeeded)
        {
            return SoldSiteAddresses.None;
        }

        var sold = SoldSiteAddresses.None;
        var prefix = job.Prefix?.Trim('/');

        if (job.Domains is { Length: > 0 })
        {
            sold |= SoldSiteAddresses.OwnDomain;
        }
        else if (!string.IsNullOrEmpty(prefix))
        {
            // A site on a prefix with no host of its own answers on the store's address.
            sold |= SoldSiteAddresses.PrefixOnStoreHost;
        }

        if (!string.IsNullOrEmpty(job.Prefix) && !string.Equals(prefix, job.TenantName, StringComparison.OrdinalIgnoreCase))
        {
            sold |= SoldSiteAddresses.ChosenPrefix;
        }

        return sold;
    }

    /// <summary>
    /// Returns the kinds of address the settings let a site be sold with.
    /// </summary>
    /// <param name="settings">The onboarding settings.</param>
    /// <returns>The kinds whose setting is on.</returns>
    public static SoldSiteAddresses GetAllowedAddresses(SubscriptionOnboardingSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        return (settings.AllowCustomDomains ? SoldSiteAddresses.OwnDomain : SoldSiteAddresses.None) |
            (settings.AllowCustomPrefix ? SoldSiteAddresses.ChosenPrefix : SoldSiteAddresses.None) |
            (settings.AllowPrefixOnStoreHost ? SoldSiteAddresses.PrefixOnStoreHost : SoldSiteAddresses.None);
    }

    /// <summary>
    /// Turns on what the store's completed sites show it already offered.
    /// </summary>
    /// <param name="settings">The onboarding settings to change.</param>
    /// <param name="jobs">The store's provisioning jobs.</param>
    /// <returns><see langword="true"/> when the settings changed.</returns>
    public static bool Apply(SubscriptionOnboardingSettings settings, IEnumerable<TenantProvisioningJob> jobs)
        => Apply(settings, GetSoldAddresses(jobs));

    /// <summary>
    /// Turns on what the store already offered.
    /// </summary>
    /// <param name="settings">The onboarding settings to change.</param>
    /// <param name="sold">What the store's completed sites were sold with.</param>
    /// <returns><see langword="true"/> when the settings changed.</returns>
    public static bool Apply(SubscriptionOnboardingSettings settings, SoldSiteAddresses sold)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var changed = false;

        // Custom domains need the operator's own host names listed first, as the settings editor requires: the default
        // tenant normally has none, so a buyer could otherwise take an alias of the store. They stay off until the list
        // is filled in.
        if (!settings.AllowCustomDomains && sold.HasFlag(SoldSiteAddresses.OwnDomain) && settings.HasReservedHosts())
        {
            settings.AllowCustomDomains = true;
            changed = true;
        }

        if (!settings.AllowCustomPrefix && sold.HasFlag(SoldSiteAddresses.ChosenPrefix))
        {
            settings.AllowCustomPrefix = true;
            changed = true;
        }

        return changed;
    }

    /// <summary>
    /// Keeps an existing store selling sites on a prefix of its own address where its completed sites show it did, now
    /// that new stores don't: a site that succeeded on a prefix with no domain of its own. A store that never sold one keeps
    /// the setting off, and the onboarding settings and the Site provisioning page tell the operator how to sell sites.
    /// </summary>
    /// <param name="settings">The onboarding settings to change.</param>
    /// <param name="jobs">The store's provisioning jobs.</param>
    /// <returns><see langword="true"/> when the settings changed.</returns>
    public static bool KeepPrefixSitesOnStoreHost(SubscriptionOnboardingSettings settings, IEnumerable<TenantProvisioningJob> jobs)
        => KeepPrefixSitesOnStoreHost(settings, GetSoldAddresses(jobs));

    /// <summary>
    /// Keeps an existing store selling sites on a prefix of its own address where it did, now that new stores don't.
    /// </summary>
    /// <param name="settings">The onboarding settings to change.</param>
    /// <param name="sold">What the store's completed sites were sold with.</param>
    /// <returns><see langword="true"/> when the settings changed.</returns>
    public static bool KeepPrefixSitesOnStoreHost(SubscriptionOnboardingSettings settings, SoldSiteAddresses sold)
    {
        ArgumentNullException.ThrowIfNull(settings);

        if (settings.AllowPrefixOnStoreHost ||
            (!string.IsNullOrWhiteSpace(settings.BaseDomain) && !settings.AllowCustomDomains) ||
            !sold.HasFlag(SoldSiteAddresses.PrefixOnStoreHost))
        {
            return false;
        }

        settings.AllowPrefixOnStoreHost = true;

        return true;
    }

    private static SoldSiteAddresses GetSoldAddresses(IEnumerable<TenantProvisioningJob> jobs)
        => (jobs ?? []).Aggregate(SoldSiteAddresses.None, (sold, job) => sold | GetSoldAddresses(job));
}
