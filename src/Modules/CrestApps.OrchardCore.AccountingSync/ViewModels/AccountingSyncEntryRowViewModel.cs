using CrestApps.OrchardCore.AccountingSync.Models;

namespace CrestApps.OrchardCore.AccountingSync.ViewModels;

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
