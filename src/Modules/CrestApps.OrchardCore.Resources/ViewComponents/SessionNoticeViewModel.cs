namespace CrestApps.OrchardCore.Resources.ViewComponents;

/// <summary>
/// Represents the notice an open page shows when the person's session ended.
/// </summary>
public sealed class SessionNoticeViewModel
{
    /// <summary>
    /// Gets or sets the identifier of the user the page was made for.
    /// </summary>
    public string UserId { get; set; }

    /// <summary>
    /// Gets or sets the address that answers whose session it is.
    /// </summary>
    public string StateUrl { get; set; }

    /// <summary>
    /// Gets or sets the address a request to counts as the person's activity.
    /// </summary>
    public string ActivityUrl { get; set; }

    /// <summary>
    /// Gets or sets the address of the sign-in page.
    /// </summary>
    public string SignInUrl { get; set; }
}
