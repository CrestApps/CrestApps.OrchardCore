namespace CrestApps.OrchardCore.Signatures.Models;

/// <summary>
/// Removes the personal data of a piece of evidence.
/// </summary>
public static class AssentEvidenceExtensions
{
    /// <summary>
    /// Removes who signed from the evidence of a signature, for a personal data erasure: the name becomes
    /// <paramref name="replacementName"/>, and the e-mail address, the users, the typed name, the drawing, the browser and
    /// the network address are removed. What was signed (the SHA-256, the version, the consent text), when and how stay,
    /// so the record still shows that the document was signed, but no longer by whom. Use it only where the record need not
    /// prove who signed: a signed signature request keeps its evidence whole.
    /// </summary>
    /// <param name="evidence">The evidence, or <see langword="null"/>.</param>
    /// <param name="replacementName">The text the name is replaced with.</param>
    public static void Anonymize(this AssentEvidence evidence, string replacementName)
    {
        if (evidence is null)
        {
            return;
        }

        evidence.SignerName = replacementName;
        evidence.SignerEmail = null;
        evidence.SignerUserId = null;
        evidence.OtherSignedInUserId = null;
        evidence.SignerParty = default;
        evidence.TypedName = null;
        evidence.DrawnImage = null;
        evidence.UserAgent = null;
        evidence.Address = null;
    }
}
