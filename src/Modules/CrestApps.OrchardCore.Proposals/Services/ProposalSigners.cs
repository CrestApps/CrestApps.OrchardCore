using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Parties;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.PersonalData;
using CrestApps.OrchardCore.Proposals.Models;
using CrestApps.OrchardCore.Signatures.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Proposals.Services;

/// <summary>
/// Tells who signs a proposal, and what the site knows about them.
/// </summary>
internal sealed class ProposalSigners
{
    // A subject needs something to find records by. This one only recognizes a person in text, so it is no user's ID.
    private const string NoUserId = "-";

    private readonly IPartyDirectory _parties;
    private readonly IServiceProvider _services;

    public ProposalSigners(IPartyDirectory parties, IServiceProvider services)
    {
        _parties = parties;
        _services = services;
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
    /// Gathers what is known about a signer: their name, addresses and phone numbers, and those of their record.
    /// </summary>
    public async Task<PersonalDataSubject> IdentifyAsync(ProposalSigner signer, Estimate estimate, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(signer);
        ArgumentNullException.ThrowIfNull(estimate);

        // An account's address and phone number are the company's.
        var party = signer.Party.IsEmpty || IsKind(signer.Party, PartyKinds.Account) ? default : signer.Party;
        var userId = IsKind(party, PartyKinds.User) ? party.Id : null;
        var subject = new PersonalDataSubject(userId ?? (string.IsNullOrWhiteSpace(signer.Email) ? NoUserId : null), signer.Email);

        subject.AddName(signer.Name);

        // The contact of the estimate may be somebody else, or the company.
        if (estimate.BillTo?.Contact is { } contact && (IsSame(contact.Name, signer.Name) || IsSame(contact.Email, signer.Email)))
        {
            subject.AddEmail(contact.Email);
            subject.AddPhoneNumber(contact.Phone.Value);
        }

        if (party.IsEmpty)
        {
            return subject;
        }

        subject.AddParty(party);

        if (await _parties.GetContactInfoAsync(party, cancellationToken) is { } known)
        {
            subject.AddName(known.Name);
            subject.AddEmail(known.Email);
            subject.AddPhoneNumber(known.Phone.Value);
        }

        // The CRM keeps more than one address and phone number of a contact. It may be off.
        if (IsKind(party, PartyKinds.Contact)
            && _services.GetService<IContactMethodsAccessor>() is { } methods
            && await _services.GetRequiredService<IContentManager>().GetAsync(party.Id, VersionOptions.Latest) is { } record)
        {
            var all = methods.Get(record);

            foreach (var address in all.EmailAddresses)
            {
                subject.AddEmail(address?.Email);
            }

            foreach (var phone in all.PhoneNumbers)
            {
                subject.AddPhoneNumber(phone?.PhoneNumber);
            }
        }

        return subject;
    }

    private static bool IsKind(PartyRef party, string kind)
        => string.Equals(party.Kind, kind, StringComparison.OrdinalIgnoreCase);

    private static bool IsSame(string one, string other)
        => !string.IsNullOrWhiteSpace(one) && string.Equals(one.Trim(), other?.Trim(), StringComparison.OrdinalIgnoreCase);

    private static string First(params string[] values)
        => Array.Find(values, value => !string.IsNullOrWhiteSpace(value))?.Trim();
}
