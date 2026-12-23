namespace CrestApps.OrchardCore.Signatures;

/// <summary>
/// The names the Signatures building block uses.
/// </summary>
public static class SignaturesConstants
{
    /// <summary>
    /// The YesSql collection signature requests are kept in.
    /// </summary>
    public const string CollectionName = "Signatures";

    /// <summary>
    /// The record kind of a signature request, as a <see cref="Records.RecordRef"/> names it.
    /// </summary>
    public const string RecordKind = "SignatureRequest";

    /// <summary>
    /// The Business Documents kind of the certificate of a signed document.
    /// </summary>
    public const string CertificateDocumentKind = "SignatureCertificate";

    /// <summary>
    /// The settings group of <b>Settings</b> → <b>Signatures</b>.
    /// </summary>
    public const string SettingsGroupId = "signatures";

    /// <summary>
    /// The purpose the network addresses of the evidence are hashed and encrypted for.
    /// </summary>
    public const string AddressPurpose = "Signatures.Evidence";

    /// <summary>
    /// The purpose of the signed token of a signing link.
    /// </summary>
    public const string TokenPurpose = "CrestApps.OrchardCore.Signatures.SigningLink";

    /// <summary>
    /// The longest drawn signature kept, as a PNG data URL.
    /// </summary>
    public const int MaxDrawnImageLength = 400_000;

    /// <summary>
    /// The longest user agent kept as evidence.
    /// </summary>
    public const int MaxUserAgentLength = 512;

    /// <summary>
    /// The longest name of a signer.
    /// </summary>
    public const int MaxNameLength = 200;

    /// <summary>
    /// The longest text of a document to sign.
    /// </summary>
    public const int MaxDocumentLength = 500_000;

    /// <summary>
    /// The e-mail group and kinds of the e-mails the Signatures feature sends.
    /// </summary>
    public const string EmailGroup = "Signatures";

    /// <summary>
    /// The kinds of e-mails the Signatures feature sends.
    /// </summary>
    public static class EmailKinds
    {
        /// <summary>
        /// The e-mail that asks a person to sign, with the signing link.
        /// </summary>
        public const string Request = "SignatureRequest";
    }

    /// <summary>
    /// The names of the routes of the Signatures feature.
    /// </summary>
    public static class RouteNames
    {
        /// <summary>
        /// The address of a signing link, with its token. It opens the signing page, whose own address doesn't hold it.
        /// </summary>
        public const string Sign = "SignaturesSign";

        /// <summary>
        /// The public signing page of a link opened in this browser.
        /// </summary>
        public const string Document = "SignaturesDocument";

        /// <summary>
        /// The form a signer declines with.
        /// </summary>
        public const string Decline = "SignaturesDecline";

        /// <summary>
        /// The signed copy a signer downloads from the signing page.
        /// </summary>
        public const string SignedCopy = "SignaturesSignedCopy";
    }

    /// <summary>
    /// The feature ids.
    /// </summary>
    public static class Features
    {
        /// <summary>
        /// The Signatures feature: signature requests, the signing page, certificates and the evidence.
        /// </summary>
        public const string Signatures = "CrestApps.OrchardCore.Signatures";
    }
}
