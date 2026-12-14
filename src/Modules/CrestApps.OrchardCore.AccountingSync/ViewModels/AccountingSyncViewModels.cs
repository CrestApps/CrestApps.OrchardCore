using CrestApps.OrchardCore.AccountingSync.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.Admin;

namespace CrestApps.OrchardCore.AccountingSync.ViewModels;

public class AccountingSyncSettingsViewModel
{
    public string ProviderName { get; set; }

    public string ConnectionId { get; set; }

    public string CompanyId { get; set; }

    public string RefreshTokenSecretName { get; set; }

    public string WebhookSecretName { get; set; }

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
}

public class AccountingMappingViewModel
{
    public string ProviderName { get; set; }

    public string Kind { get; set; }

    public string LocalId { get; set; }

    public string LocalName { get; set; }

    public string ExternalId { get; set; }

    public string ExternalName { get; set; }

    [BindNever]
    public IList<SelectListItem> Providers { get; set; } = [];

    [BindNever]
    public IList<SelectListItem> Kinds { get; set; } = [];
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
