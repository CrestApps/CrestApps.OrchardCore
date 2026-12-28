using CrestApps.OrchardCore.AccountingSync.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.Admin;
using OrchardCore.Secrets;

namespace CrestApps.OrchardCore.AccountingSync.ViewModels;

public class AccountingSyncSettingsViewModel
{
    public string ProviderName { get; set; }

    public string ConnectionId { get; set; }

    public string CompanyId { get; set; }

    public string RefreshTokenSecretName { get; set; }

    public SecretInputViewModel WebhookKey { get; set; }

    public bool RemoveWebhookKey { get; set; }

    [BindNever]
    public bool HasWebhookKey { get; set; }

    public bool ExportInvoices { get; set; }

    public bool ExportCreditNotes { get; set; }

    public bool ImportPayments { get; set; }

    public DateOnly? ExportFrom { get; set; }

    public string DefaultItemId { get; set; }

    public string DeferredRevenueItemId { get; set; }

    public string DeferredRevenueAccountId { get; set; }

    public string RevenueAccountId { get; set; }

    public bool ExportPrepaidUsage { get; set; }

    [BindNever]
    public IList<SelectListItem> Providers { get; set; } = [];

    [BindNever]
    public IList<SelectListItem> Connections { get; set; } = [];

    [BindNever]
    public IList<SelectListItem> Secrets { get; set; } = [];

    [BindNever]
    public string WebhookUrl { get; set; }

    [BindNever]
    public string NotReadyReason { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the chosen package is set up and can be searched, so its items are
    /// picked from it instead of typed.
    /// </summary>
    [BindNever]
    public bool CanPickFromPackage { get; set; }
}

public class AccountingMappingViewModel
{
    public string ProviderName { get; set; }

    public string Kind { get; set; }

    public string LocalId { get; set; }

    public string LocalName { get; set; }

    public string ExternalId { get; set; }

    public string ExternalName { get; set; }

    /// <summary>
    /// Gets or sets the customer picked as the site record (<c>Kind:Id</c> of a party).
    /// </summary>
    public string PickedCustomerId { get; set; }

    /// <summary>
    /// Gets or sets the package record picked for each kind of mapping; the one of the mapping's kind is kept.
    /// </summary>
    public Dictionary<string, string> PickedExternalIds { get; set; } = [];

    [BindNever]
    public IList<SelectListItem> Providers { get; set; } = [];

    [BindNever]
    public IList<SelectListItem> Kinds { get; set; } = [];

    /// <summary>
    /// Gets or sets a value indicating whether the chosen package is set up and can be searched.
    /// </summary>
    [BindNever]
    public bool CanPickFromPackage { get; set; }
}

public class AccountingMappingsIndexViewModel
{
    public string Search { get; set; }

    public string Kind { get; set; }

    [BindNever]
    public AdminListContext List { get; set; }
}

public class AccountingSyncLogIndexViewModel
{
    public string Search { get; set; }

    public string Kind { get; set; }

    public string Status { get; set; }

    [BindNever]
    public bool CanManage { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether an accounting package is chosen, so entries can be sent.
    /// </summary>
    [BindNever]
    public bool HasProvider { get; set; }

    [BindNever]
    public AdminListContext List { get; set; }
}

public class AccountingSyncEntryRowViewModel
{
    public AccountingSyncEntry Entry { get; set; }

    public bool ShowAmount { get; set; }

    public bool CanManage { get; set; }

    public string ProviderDisplayName { get; set; }

    public DateTimeOffset? Created { get; set; }

    public DateTimeOffset? Completed { get; set; }

    public DateTimeOffset? NextAttempt { get; set; }
}
