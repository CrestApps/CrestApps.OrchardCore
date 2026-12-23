namespace CrestApps.OrchardCore.Signatures.Models;

/// <summary>
/// What a person gives on the signing page.
/// </summary>
public sealed class SignatureSubmission
{
    /// <summary>
    /// Gets or sets how the person signs.
    /// </summary>
    public AssentMethod Method { get; set; }

    /// <summary>
    /// Gets or sets the person's full name, as they confirm it.
    /// </summary>
    public string SignerName { get; set; }

    /// <summary>
    /// Gets or sets the name the person typed to sign, with <see cref="AssentMethod.Typed"/>.
    /// </summary>
    public string TypedName { get; set; }

    /// <summary>
    /// Gets or sets the drawn signature as a PNG data URL, with <see cref="AssentMethod.Drawn"/>.
    /// </summary>
    public string DrawnImage { get; set; }

    /// <summary>
    /// Gets or sets whether the person checked that they read and agree to the document and the consent text.
    /// </summary>
    public bool Agreed { get; set; }

    /// <summary>
    /// Gets or sets the network address of the request.
    /// </summary>
    public string RemoteAddress { get; set; }

    /// <summary>
    /// Gets or sets the user agent of the request.
    /// </summary>
    public string UserAgent { get; set; }

    /// <summary>
    /// Gets or sets the id of the signed-in user, when someone is signed in.
    /// </summary>
    public string UserId { get; set; }

    /// <summary>
    /// Gets or sets the e-mail address of the signed-in user, when someone is signed in.
    /// </summary>
    public string UserEmail { get; set; }
}
