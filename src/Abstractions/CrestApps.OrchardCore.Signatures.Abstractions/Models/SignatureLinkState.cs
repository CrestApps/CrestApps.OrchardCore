namespace CrestApps.OrchardCore.Signatures.Models;

/// <summary>
/// What a signing link opens.
/// </summary>
public enum SignatureLinkState
{
    /// <summary>
    /// The link is not one this site made, was altered, or is too old to read.
    /// </summary>
    Invalid = 0,

    /// <summary>
    /// The document is waiting for the person's signature.
    /// </summary>
    Open = 1,

    /// <summary>
    /// The document was signed already.
    /// </summary>
    Signed = 2,

    /// <summary>
    /// The person declined to sign.
    /// </summary>
    Declined = 3,

    /// <summary>
    /// The link expired.
    /// </summary>
    Expired = 4,

    /// <summary>
    /// The request was revoked.
    /// </summary>
    Revoked = 5,

    /// <summary>
    /// A newer link was sent for the request, so this one no longer works.
    /// </summary>
    Replaced = 6,

    /// <summary>
    /// The link is for another person than the one signed in, who learns nothing about the request.
    /// </summary>
    WrongPerson = 7,
}
