namespace CrestApps.OrchardCore.Users;

/// <summary>
/// What asked a person to confirm their password outside of a page (see <see cref="IConnectionPasswordConfirmation"/>).
/// </summary>
public sealed class PasswordConfirmationRequest
{
    /// <summary>
    /// Gets or sets a value indicating whether the assistant in the person's own browser asked. Otherwise an application
    /// that is connected to their account did.
    /// </summary>
    public bool IsBrowser { get; set; }

    /// <summary>
    /// Gets or sets the client id of the application, when it is known.
    /// </summary>
    public string Client { get; set; }
}
