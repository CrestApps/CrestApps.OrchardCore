namespace CrestApps.OrchardCore.Subscriptions.Core.Services;

/// <summary>
/// The kinds of address a store's completed sites were sold with (<see cref="SubscriptionOnboardingUpgrade"/>).
/// </summary>
[Flags]
public enum SoldSiteAddresses
{
    /// <summary>
    /// No completed site.
    /// </summary>
    None = 0,

    /// <summary>
    /// A domain of the buyer's own.
    /// </summary>
    OwnDomain = 1,

    /// <summary>
    /// A prefix the buyer chose, other than the site's name.
    /// </summary>
    ChosenPrefix = 2,

    /// <summary>
    /// A prefix of the store's own address, with no domain.
    /// </summary>
    PrefixOnStoreHost = 4,
}
