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
}
