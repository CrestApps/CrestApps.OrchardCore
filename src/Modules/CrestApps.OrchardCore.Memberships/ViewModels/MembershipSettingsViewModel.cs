using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Memberships.ViewModels;

public class MembershipSettingsViewModel
{
    public string[] GrantableRoles { get; set; } = [];

    [BindNever]
    public IReadOnlyList<string> AvailableRoles { get; set; } = [];
}
