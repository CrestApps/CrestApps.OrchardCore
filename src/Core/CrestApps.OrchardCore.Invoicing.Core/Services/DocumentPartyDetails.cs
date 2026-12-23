using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Customers.Models;
using CrestApps.OrchardCore.Customers.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.Taxation.Models;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Invoicing.Core.Services;

/// <summary>
/// Fills in who a document bills from what is on record about them: their contact, addresses, tax ID and exemption, which
/// decide its taxes.
/// </summary>
public static class DocumentPartyDetails
{
    /// <summary>
    /// Fills what a document leaves empty about who it bills: from their billing profile, and for a user no profile source
    /// knows, their name and e-mail address from the user store.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="billTo">Who the document bills.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Their billing profile, or <see langword="null"/> when there is none.</returns>
    public static async Task<PartyBillingProfile> FillAsync(IServiceProvider services, DocumentParty billTo, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(billTo);

        var party = billTo.Party;

        if (party.IsEmpty)
        {
            return null;
        }

        var profile = services.GetService<IPartyBillingProfileService>() is { } profiles ? await profiles.GetAsync(party, cancellationToken) : null;

        if (profile is not null)
        {
            billTo.Contact = Merge(billTo.Contact, profile.Contact);
            billTo.ShippingAddress ??= profile.ShippingAddress;
            billTo.TaxId ??= profile.TaxId;

            if (profile.TaxExempt && billTo.TaxTreatment == TaxTreatment.Taxable)
            {
                billTo.TaxTreatment = TaxTreatment.Exempt;
            }

            foreach (var copy in profile.CopyTo ?? [])
            {
                if (!billTo.CopyTo.Contains(copy, StringComparer.OrdinalIgnoreCase))
                {
                    billTo.CopyTo.Add(copy);
                }
            }
        }

        if (string.Equals(party.Kind, PartyKinds.User, StringComparison.OrdinalIgnoreCase) &&
            (string.IsNullOrWhiteSpace(billTo.Contact?.Name) || string.IsNullOrWhiteSpace(billTo.Contact?.Email)) &&
            services.GetService<ICustomerContactResolver>() is { } contacts &&
            await contacts.ResolveAsync(CustomerOwner.ForUser(party.Id), null, cancellationToken) is { } contact)
        {
            billTo.Contact = Merge(billTo.Contact, ContactInfo.From(contact.DisplayName, contact.Email, null));
        }

        if (string.IsNullOrWhiteSpace(billTo.Contact?.Name) &&
            services.GetService<IPartyDirectory>() is { } directory &&
            await directory.GetNameAsync(party, cancellationToken) is { Length: > 0 } name)
        {
            billTo.Contact = Merge(billTo.Contact, ContactInfo.From(name, null, null));
        }

        return profile;
    }

    // Keeps what the document already says, filling only what it leaves empty.
    private static ContactInfo Merge(ContactInfo current, ContactInfo fallback)
    {
        if (fallback is null)
        {
            return current;
        }

        if (current is null)
        {
            return fallback;
        }

        return new ContactInfo
        {
            Name = string.IsNullOrWhiteSpace(current.Name) ? fallback.Name : current.Name,
            Email = string.IsNullOrWhiteSpace(current.Email) ? fallback.Email : current.Email,
            Phone = current.Phone.HasValue ? current.Phone : fallback.Phone,
            Address = current.Address ?? fallback.Address,
        };
    }
}
