using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Parties;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.PersonalData;
using CrestApps.OrchardCore.Proposals.Models;
using CrestApps.OrchardCore.Signatures.Core.Services;

namespace CrestApps.OrchardCore.Proposals.Services;

/// <summary>
/// Tells who signs a proposal, and what the site knows about them.
/// </summary>
internal sealed class ProposalSigners
{
    // A subject needs something to find records by. This one only recognizes a person in text, so it is no user's ID.
    private const string NoUserId = "-";

    private readonly IPartyDirectory _parties;

    public ProposalSigners(IPartyDirectory parties)
    {
        _parties = parties;
    }

    /// <summary>
    /// Finds who signs a proposal: whoever its terms say, or else the person it is prepared for. Any of it may be unknown.
    /// </summary>
    public async Task<ProposalSigner> FindAsync(Estimate estimate, ProposalTerms terms, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(estimate);
        ArgumentNullException.ThrowIfNull(terms);

        var known = terms.SignerParty.IsEmpty ? null : await _parties.GetContactInfoAsync(terms.SignerParty, cancellationToken);
        var contact = estimate.BillTo?.Contact;

        // The estimate's contact is a person only when no other one is chosen. Its name may be the company's, which is why
        // the name can be typed.
        return new ProposalSigner
        {
            Name = SignerNames.Clean(First(terms.SignerName, known?.Name, terms.SignerParty.IsEmpty ? contact?.Name : null)),
            Email = First(terms.SignerEmail, known?.Email, terms.SignerParty.IsEmpty ? contact?.Email : null),
            Party = !terms.SignerParty.IsEmpty
                ? terms.SignerParty
                : estimate.BillTo?.Party is { IsEmpty: false, Kind: not PartyKinds.Account } person ? person : default,
        };
    }

    /// <summary>
    /// Gathers what is known about a signer: their name, which is enough by itself, and address.
    /// </summary>
    public static PersonalDataSubject Identify(ProposalSigner signer)
    {
        ArgumentNullException.ThrowIfNull(signer);

        var subject = new PersonalDataSubject(string.IsNullOrWhiteSpace(signer.Email) ? NoUserId : null, signer.Email);
        subject.AddName(signer.Name);

        return subject;
    }

    private static string First(params string[] values)
        => Array.Find(values, value => !string.IsNullOrWhiteSpace(value))?.Trim();
}
