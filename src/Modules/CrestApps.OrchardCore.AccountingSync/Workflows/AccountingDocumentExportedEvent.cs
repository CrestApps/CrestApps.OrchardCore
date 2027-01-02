using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.AccountingSync.Workflows;

public sealed class AccountingDocumentExportedEvent : AccountingSyncEventActivity
{
    public AccountingDocumentExportedEvent(IStringLocalizer<AccountingDocumentExportedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    public override string Name => nameof(AccountingDocumentExportedEvent);

    public override LocalizedString DisplayText => S["Accounting Document Exported"];
}
