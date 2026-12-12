using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Accounts.Services;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Accounts.ViewModels;

public class AccountHealthViewModel
{
    public AccountHealth Health { get; set; }

    /// <summary>
    /// Returns the color of a score: green from 75, amber from 50, red below.
    /// </summary>
    public static string ColorOf(int? score)
        => score switch
        {
            null => "text-bg-light border",
            >= 75 => "text-bg-success",
            >= 50 => "text-bg-warning",
            _ => "text-bg-danger",
        };
}

public class AccountRollUpViewModel
{
    internal IReadOnlyList<AccountRollUpRow> Children { get; set; } = [];
}

public class AccountHealthSettingsViewModel
{
    public List<AccountHealthWeightViewModel> Weights { get; set; } = [];
}

public class AccountHealthWeightViewModel
{
    public string Key { get; set; }

    [BindNever]
    public string Name { get; set; }

    public int Weight { get; set; }
}
