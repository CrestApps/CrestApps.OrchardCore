namespace CrestApps.OrchardCore.Subscriptions.Core.Services;

/// <summary>
/// Why a tenant purchase was refused.
/// </summary>
public enum TenantPurchaseErrorCode
{
    NameRequired,
    InvalidName,
    NameTaken,
    PrefixRequired,
    InvalidPrefix,
    ReservedPrefix,
    PrefixTaken,
    PrefixNotAllowed,
    CustomDomainsNotAllowed,
    InvalidHost,
    ReservedHost,
    HostTaken,
    RecipeNotAllowed,
    FeatureProfileRequired,
    FeatureProfileNotFound,
    TooManyDomains,
    OwnHostRequired,

    /// <summary>
    /// The address isn't one a site of this parent tenant can have. The error's value says why, in the language of the request.
    /// </summary>
    AddressRefused,

    /// <summary>
    /// The store can't create another site, because it reached its limit.
    /// </summary>
    StoreFull,
}
