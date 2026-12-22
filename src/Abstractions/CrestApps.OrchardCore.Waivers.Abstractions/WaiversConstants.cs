namespace CrestApps.OrchardCore.Waivers;

/// <summary>
/// The constants of the Waivers module.
/// </summary>
public static class WaiversConstants
{
    /// <summary>
    /// The YesSql collection waiver documents and signatures are kept in.
    /// </summary>
    public const string CollectionName = "Waivers";

    /// <summary>
    /// The party kind of a person a guardian signs for who has no record of their own on the site, such as a child. The
    /// id is made when the guardian first signs for them, and the guardians who signed for them are its members.
    /// </summary>
    public const string DependentPartyKind = "Dependent";

    /// <summary>
    /// The record kind of a waiver document: the owner of the signature requests of a waiver, and of their signed copies.
    /// </summary>
    public const string DocumentRecordKind = "WaiverDocument";

    /// <summary>
    /// The most bytes a drawn signature may take, as the PNG data URL the browser sends.
    /// </summary>
    public const int MaxDrawnSignatureLength = 400_000;

    /// <summary>
    /// The address of the page where the signed-in user signs a document, for themself or for someone in their care.
    /// </summary>
    public const string SignPath = "~/waivers/sign";

    /// <summary>
    /// The address of the page that lists what the signed-in user and the people in their care have signed.
    /// </summary>
    public const string MyWaiversPath = "~/waivers";

    /// <summary>
    /// The names of the recipe steps and deployment steps.
    /// </summary>
    public static class RecipeSteps
    {
        /// <summary>
        /// The waiver documents with their versions.
        /// </summary>
        public const string Documents = "WaiverDocuments";

        /// <summary>
        /// The signatures.
        /// </summary>
        public const string Signatures = "WaiverSignatures";
    }

    /// <summary>
    /// The feature identifiers.
    /// </summary>
    public static class Features
    {
        /// <summary>
        /// Waivers and consent forms.
        /// </summary>
        public const string Waivers = "CrestApps.OrchardCore.Waivers";

        /// <summary>
        /// Signing links: a waiver sent to a person as a single-use link they sign without an account, through
        /// Signatures.
        /// </summary>
        public const string SigningLinks = "CrestApps.OrchardCore.Waivers.SigningLinks";
    }
}
