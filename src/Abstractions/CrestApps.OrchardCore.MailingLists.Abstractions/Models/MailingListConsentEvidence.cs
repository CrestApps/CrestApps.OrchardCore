using CrestApps.Core.Security;
using CrestApps.OrchardCore.Consent.Grants;

namespace CrestApps.OrchardCore.MailingLists.Models;

/// <summary>
/// What a person agreed to when they joined a mailing list, and how they confirmed it, kept as proof of consent. The
/// addresses are kept the way the Mailing Lists settings say (<see cref="MailingListConsentSettings"/>). The text's
/// version is <see cref="MailingList.ConsentTextVersion"/>, and the form is the sign-up widget's content item id or the
/// page URL.
/// </summary>
public sealed class MailingListConsentEvidence : ConsentEvidence
{
    /// <summary>
    /// Gets or sets when the last confirmation e-mail of the sign-up was sent (UTC).
    /// </summary>
    public DateTime? ConfirmationSentUtc { get; set; }

    /// <summary>
    /// Gets or sets when the person confirmed the address (UTC): a click on <b>Confirm</b>, or a sign-up the person's
    /// own confirmed account proved.
    /// </summary>
    public DateTime? ConfirmedUtc { get; set; }

    /// <summary>
    /// Gets or sets the address the confirming request came from, kept the way the settings say.
    /// </summary>
    public StoredRemoteAddress ConfirmedAddress { get; set; }

    /// <summary>
    /// Gets or sets the user agent of the confirming request.
    /// </summary>
    public string ConfirmedUserAgent { get; set; }

    /// <summary>
    /// Gets or sets the address an earlier version kept as it is. The consent address upgrade keeps it in
    /// <see cref="SignUpAddress"/> the way the settings say, and clears it.
    /// </summary>
    public string ClientAddress { get; set; }
}
