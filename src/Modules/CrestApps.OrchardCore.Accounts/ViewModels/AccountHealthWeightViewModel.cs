using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Accounts.ViewModels;

public class AccountHealthWeightViewModel
{
    public string Key { get; set; }

    [BindNever]
    public string Name { get; set; }

    public int Weight { get; set; }
}
