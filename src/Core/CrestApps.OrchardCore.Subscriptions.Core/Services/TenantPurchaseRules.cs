namespace CrestApps.OrchardCore.Subscriptions.Core.Services;

/// <summary>
/// The rules a tenant purchase is held to: the plan's recipe and the operator's onboarding settings.
/// </summary>
public sealed class TenantPurchaseRules
{
    /// <summary>
    /// Gets or sets the recipe the plan names. A purchase may use no other.
    /// </summary>
    public string PlanRecipeName { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the buyer may choose the prefix. Otherwise it is derived from the name.
    /// </summary>
    public bool AllowCustomPrefix { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the buyer may name host names of their own.
    /// </summary>
    public bool AllowCustomDomains { get; set; }

    /// <summary>
    /// Gets or sets the prefixes no tenant may take, compared without case.
    /// </summary>
    public IEnumerable<string> ReservedPrefixes { get; set; } = [];

    /// <summary>
    /// Gets or sets the host names no tenant may take, such as the operator's own, compared without case.
    /// </summary>
    public IEnumerable<string> ReservedHosts { get; set; } = [];

    /// <summary>
    /// Gets or sets the domain under which each sold tenant gets its own host, <c>{name}.{BaseDomain}</c>, when the buyer
    /// may not name their own. Empty means tenants answer on a prefix.
    /// </summary>
    public string BaseDomain { get; set; }

    /// <summary>
    /// Gets or sets the admin URL prefix, which is always reserved.
    /// </summary>
    public string AdminPrefix { get; set; }

    /// <summary>
    /// Gets or sets the feature profiles that exist on the host, or <see langword="null"/> when they can't be read (the
    /// Feature Profiles feature is off). Orchard Core treats a profile it can't find as "every feature allowed", so a
    /// purchase may name only one of these.
    /// </summary>
    public IReadOnlyCollection<string> KnownFeatureProfiles { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether a sold tenant must answer on a host of its own (the base domain's or the
    /// buyer's), so a tenant on a prefix of the store's own address is refused. A tenant on a prefix runs in the store's
    /// origin and receives its cookies, so this is what the operator gets unless they choose prefix tenants explicitly.
    /// </summary>
    public bool RequireOwnHost { get; set; }

    /// <summary>
    /// Gets or sets the most host names one tenant may name.
    /// </summary>
    public int MaxDomains { get; set; } = TenantPurchaseValidator.DefaultMaxDomains;

    /// <summary>
    /// Gets or sets a value indicating whether a sold site gets the table prefix its name derives to, as it does on a shared
    /// database. Only then can its tables meet another site's, so only then is a name whose prefix is in use refused. It
    /// is <see langword="true"/> unless the host is known to give sold sites a database of their own (SQLite) or a prefix.
    /// </summary>
    public bool DerivesTablePrefix { get; set; } = true;
}
