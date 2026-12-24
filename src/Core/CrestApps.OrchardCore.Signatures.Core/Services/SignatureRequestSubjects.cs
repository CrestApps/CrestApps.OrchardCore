using CrestApps.OrchardCore.PersonalData;
using CrestApps.OrchardCore.Signatures.Models;

namespace CrestApps.OrchardCore.Signatures.Core.Services;

/// <summary>
/// Tells the person who signs from the party they sign for, when a privacy request finds a signature request.
/// </summary>
public static class SignatureRequestSubjects
{
    /// <summary>
    /// Gets whether the person a privacy request is about is who was asked to sign. A request found by its party alone can
    /// have been signed by someone else for them, whose details aren't theirs: it takes the person's name too.
    /// </summary>
    /// <param name="request">The signature request.</param>
    /// <param name="subject">The person.</param>
    /// <returns><see langword="true"/> when they are.</returns>
    public static bool IsSigner(SignatureRequest request, PersonalDataSubject subject)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(subject);

        return subject.IsEmail(request.Signer.Email)
            || subject.IsUser(request.Signer.GetUserId())
            || subject.IsUser(request.Evidence?.SignerUserId)
            || (subject.IsParty(request.Signer.Party) && subject.Names.Contains(request.Signer.Name?.Trim(), StringComparer.OrdinalIgnoreCase));
    }
}
