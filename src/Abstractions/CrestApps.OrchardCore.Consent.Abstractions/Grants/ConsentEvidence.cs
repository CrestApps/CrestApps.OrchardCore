using CrestApps.Core.Security;

namespace CrestApps.OrchardCore.Consent.Grants;

/// <summary>
/// What a person agreed to and how it was recorded: the one shape every module keeps proof of consent in. Network
/// addresses are kept through <see cref="IRemoteAddressProtector"/>, never as the request gave them.
/// </summary>
public class ConsentEvidence
{
    /// <summary>
    /// Gets or sets the exact wording the person was shown or read.
    /// </summary>
    public string Text { get; set; }

    /// <summary>
    /// Gets or sets the version of the wording, when its owner counts versions.
    /// </summary>
    public int TextVersion { get; set; }

    /// <summary>
    /// Gets or sets where the person agreed, such as a form's id, the page's URL or the name of a paper form.
    /// </summary>
    public string Form { get; set; }

    /// <summary>
    /// Gets or sets when the person agreed (UTC).
    /// </summary>
    public DateTime AgreedUtc { get; set; }

    /// <summary>
    /// Gets or sets the address the request came from, kept the way the module that recorded it says.
    /// </summary>
    public StoredRemoteAddress SignUpAddress { get; set; }

    /// <summary>
    /// Gets or sets the user agent of the request.
    /// </summary>
    public string SignUpUserAgent { get; set; }

    /// <summary>
    /// Gets or sets the id of the user who recorded the consent for the person, having confirmed that it was given.
    /// </summary>
    public string AddedByUserId { get; set; }
}
