using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.AccountingSync.Workflows;

public sealed class AccountingSyncFailedEvent : AccountingSyncEventActivity
{
    public AccountingSyncFailedEvent(IStringLocalizer<AccountingSyncFailedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    public override string Name => nameof(AccountingSyncFailedEvent);

    public override LocalizedString DisplayText => S["Accounting Sync Failed"];
}
