using CrestApps.OrchardCore.SensitiveData;

namespace CrestApps.OrchardCore.MailingLists.Models;

/// <summary>
/// What a person agreed to when they joined a mailing list, and how they confirmed it, kept as proof of consent. The
/// addresses are kept the way the Mailing Lists settings say (<see cref="MailingListConsentSettings"/>).
/// </summary>
public sealed class MailingListConsentEvidence
{
    /// <summary>
    /// Gets or sets the consent text the form showed.
    /// </summary>
    public string Text { get; set; }

    /// <summary>
    /// Gets or sets the version of the list's consent text the form showed (<see cref="MailingList.ConsentTextVersion"/>).
    /// </summary>
    public int TextVersion { get; set; }

    /// <summary>
    /// Gets or sets where the person agreed, such as the sign-up widget's content item id or the page URL.
    /// </summary>
    public string Form { get; set; }

    /// <summary>
    /// Gets or sets when the person agreed (UTC).
    /// </summary>
    public DateTime AgreedUtc { get; set; }

    /// <summary>
    /// Gets or sets the address the sign-up request came from, kept the way the settings say.
    /// </summary>
    public StoredRemoteAddress SignUpAddress { get; set; }

    /// <summary>
    /// Gets or sets the user agent of the sign-up request.
    /// </summary>
    public string SignUpUserAgent { get; set; }

    /// <summary>
    /// Gets or sets the id of the admin who added the person, having confirmed that they hold the person's consent.
    /// </summary>
    public string AddedByUserId { get; set; }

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
