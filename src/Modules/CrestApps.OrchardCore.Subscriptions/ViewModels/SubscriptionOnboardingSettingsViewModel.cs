using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.Secrets;

namespace CrestApps.OrchardCore.Subscriptions.ViewModels;

/// <summary>
/// Represents the editable tenant onboarding settings for subscription flows.
/// </summary>
public class SubscriptionOnboardingSettingsViewModel
{
    /// <summary>
    /// Gets or sets the database provider every provisioned site is created with.
    /// </summary>
    public string DatabaseProvider { get; set; }

    /// <summary>
    /// Gets or sets a new connection string provisioned sites are created with. It is never filled with the stored
    /// one; leaving it blank keeps the stored connection string.
    /// </summary>
    public SecretInputViewModel ConnectionString { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether a connection string is stored.
    /// </summary>
    public bool HasConnectionString { get; set; }

    /// <summary>
    /// Gets or sets the schema provisioned sites are created in.
    /// </summary>
    public string Schema { get; set; }

    /// <summary>
    /// Gets or sets the database providers this installation can create a site on.
    /// </summary>
    public IEnumerable<SelectListItem> DatabaseProviders { get; set; }

    public bool AllowCustomPrefix { get; set; }

    public bool AllowCustomDomains { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether a sold site may answer on a prefix of this store's own address.
    /// </summary>
    public bool AllowPrefixOnStoreHost { get; set; }

    public string ReservedPrefixes { get; set; }

    public string ReservedHosts { get; set; }

    public string BaseDomain { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the stored settings give a sold site whose buyer names no domain somewhere
    /// to answer. The editor warns when they don't. Shown only, never bound.
    /// </summary>
    [BindNever]
    public bool GivesSoldSitesAnAddress { get; set; }
}
