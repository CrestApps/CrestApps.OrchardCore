namespace CrestApps.OrchardCore.Users.ViewModels;

/// <summary>
/// The notice, on a user's page, that the user's password and other sign-ins are paused.
/// </summary>
public class HeldCredentialsViewModel
{
    /// <summary>
    /// Gets or sets the user's id.
    /// </summary>
    public string UserId { get; set; }

    /// <summary>
    /// Gets or sets the address the user has to confirm.
    /// </summary>
    public string Email { get; set; }
}
