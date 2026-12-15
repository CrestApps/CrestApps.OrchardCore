using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Users.ViewModels;

/// <summary>
/// The Session Policy settings editor.
/// </summary>
public class SessionPolicySettingsViewModel
{
    public int IdleMinutes { get; set; }

    public int AbsoluteHours { get; set; }

    public string[] TwoFactorPermissions { get; set; } = [];

    public string[] TwoFactorRoles { get; set; } = [];

    public int PasswordMinLength { get; set; }

    public int PasswordMinUniqueChars { get; set; }

    public int MaxFailedSignIns { get; set; }

    public int LockoutMinutes { get; set; }

    [BindNever]
    public IList<SelectListItem> Permissions { get; set; } = [];

    [BindNever]
    public IList<SelectListItem> Roles { get; set; } = [];
}
