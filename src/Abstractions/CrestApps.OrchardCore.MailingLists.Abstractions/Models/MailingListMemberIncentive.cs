namespace CrestApps.OrchardCore.MailingLists.Models;

/// <summary>
/// The welcome offer a member was given, kept in the member's properties by the feature that gave it, so the member's
/// page can show it and a provider that holds welcome offers (<see cref="Services.MailingListProviderCapabilities.DeliversWelcomeOffer"/>)
/// can write its code to the member's profile.
/// </summary>
public sealed class MailingListMemberIncentive
{
    /// <summary>
    /// Gets or sets the code.
    /// </summary>
    public string Code { get; set; }

    /// <summary>
    /// Gets or sets when the offer ends (UTC), when it has an end.
    /// </summary>
    public DateTime? ExpiresUtc { get; set; }

    /// <summary>
    /// Gets or sets whether the list's provider writes the code to the member's profile, so the site sends no e-mail of
    /// it: the provider's own welcome automation sends it.
    /// </summary>
    public bool ForProvider { get; set; }
}
