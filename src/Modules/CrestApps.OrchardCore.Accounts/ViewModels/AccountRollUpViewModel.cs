using CrestApps.OrchardCore.Accounts.Services;

namespace CrestApps.OrchardCore.Accounts.ViewModels;

public class AccountRollUpViewModel
{
    internal IReadOnlyList<AccountRollUpRow> Children { get; set; } = [];
}
