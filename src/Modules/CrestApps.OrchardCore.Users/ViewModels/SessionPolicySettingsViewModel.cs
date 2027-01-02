namespace CrestApps.OrchardCore.Users.ViewModels;

/// <summary>
/// The Session Policy settings editor.
/// </summary>
public class SessionPolicySettingsViewModel
{
    public int IdleMinutes { get; set; }

    public int AbsoluteHours { get; set; }

    public int PasswordMinLength { get; set; }

    public int PasswordMinUniqueChars { get; set; }

    public int MaxFailedSignIns { get; set; }

    public int LockoutMinutes { get; set; }
}
