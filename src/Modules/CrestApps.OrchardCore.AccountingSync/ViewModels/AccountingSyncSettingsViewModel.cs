using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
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
