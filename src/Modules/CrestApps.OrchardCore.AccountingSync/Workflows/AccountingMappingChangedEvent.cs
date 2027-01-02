using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.AccountingSync.Workflows;

public sealed class AccountingMappingChangedEvent : AccountingSyncEventActivity
{
    public AccountingMappingChangedEvent(IStringLocalizer<AccountingMappingChangedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    public override string Name => nameof(AccountingMappingChangedEvent);

    public override LocalizedString DisplayText => S["Accounting Mapping Changed"];
}
