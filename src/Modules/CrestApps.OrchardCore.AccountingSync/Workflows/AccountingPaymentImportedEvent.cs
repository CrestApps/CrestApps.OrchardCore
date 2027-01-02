using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.AccountingSync.Workflows;

public sealed class AccountingPaymentImportedEvent : AccountingSyncEventActivity
{
    public AccountingPaymentImportedEvent(IStringLocalizer<AccountingPaymentImportedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    public override string Name => nameof(AccountingPaymentImportedEvent);

    public override LocalizedString DisplayText => S["Accounting Payment Imported"];
}
