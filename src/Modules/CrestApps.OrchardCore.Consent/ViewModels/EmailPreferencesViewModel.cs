namespace CrestApps.OrchardCore.Consent.ViewModels;

/// <summary>
/// What the e-mail preferences page shows for one unsubscribe link.
/// </summary>
public sealed class EmailPreferencesViewModel
{
    /// <summary>
    /// Gets or sets the link's token, which the page's buttons post back.
    /// </summary>
    public string Token { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the link is valid: signed by this site for unsubscribing, and not expired.
    /// </summary>
    public bool IsValid { get; set; }

    /// <summary>
    /// Gets or sets the e-mail address the link was sent to.
    /// </summary>
    public string Email { get; set; }

    /// <summary>
    /// Gets or sets the name of what the link stops, such as a mailing list's name, or <see langword="null"/> when it no
    /// longer exists.
    /// </summary>
    public string ScopeTitle { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the link stops all marketing e-mail, so the page offers one button.
    /// </summary>
    public bool IsAllMarketing { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the link's own scope can be stopped on its own, apart from all
    /// marketing e-mail.
    /// </summary>
    public bool CanUnsubscribeScope { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether stopping the link's scope also stops all marketing e-mail, so the page
    /// doesn't offer "stop all marketing e-mail" beside it.
    /// </summary>
    public bool ScopeStopsAllMarketing { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the person just stopped the link's scope.
    /// </summary>
    public bool Unsubscribed { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the person just stopped all marketing e-mail.
    /// </summary>
    public bool StoppedAllMarketing { get; set; }

    /// <summary>
    /// Gets the choices the person can switch, such as every mailing list the address is on.
    /// </summary>
    public IList<EmailPreferenceChoiceViewModel> Choices { get; } = [];

    /// <summary>
    /// Gets or sets whether the choices were just saved.
    /// </summary>
    public bool Saved { get; set; }

    /// <summary>
    /// Gets or sets the choices that wait for the person to confirm by e-mail.
    /// </summary>
    public IReadOnlyList<string> ConfirmationsSent { get; set; } = [];

    /// <summary>
    /// Gets or sets the choices that could not be turned on.
    /// </summary>
    public IReadOnlyList<string> Refused { get; set; } = [];
}

/// <summary>
/// A choice of the e-mail preferences page, with its switch.
/// </summary>
public sealed class EmailPreferenceChoiceViewModel
{
    /// <summary>
    /// Gets or sets the key the switch posts.
    /// </summary>
    public string Key { get; set; }

    /// <summary>
    /// Gets or sets the name people see.
    /// </summary>
    public string Title { get; set; }

    /// <summary>
    /// Gets or sets what the person gets.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets whether the switch is on.
    /// </summary>
    public bool IsOn { get; set; }

    /// <summary>
    /// Gets or sets whether the address waits for the person to confirm it.
    /// </summary>
    public bool AwaitsConfirmation { get; set; }
}
