using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.OutboundRules.Facts;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.PhoneNumbers;

namespace CrestApps.OrchardCore.Omnichannel.Core.OutboundRules;

/// <summary>
/// Gives the other numbers of a CRM contact, so calls to each of them count as contacts with the same person.
/// </summary>
public sealed class ContactRelatedNumberSource : IRelatedNumberSource
{
    private readonly IOmnichannelContactPhoneLookup _phoneLookup;

    /// <summary>
    /// Initializes a new instance of the <see cref="ContactRelatedNumberSource"/> class.
    /// </summary>
    /// <param name="phoneLookup">Finds the numbers of a contact.</param>
    public ContactRelatedNumberSource(IOmnichannelContactPhoneLookup phoneLookup)
    {
        _phoneLookup = phoneLookup;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyCollection<PhoneNumber>> GetNumbersAsync(OutboundFactContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Request.Party is not { Kind: PartyKinds.Contact, IsEmpty: false } party)
        {
            return [];
        }

        var rows = await _phoneLookup.GetNumbersAsync([party.Id], OmnichannelContactVersion.Any, cancellationToken);

        return [.. rows
            .Select(row => PhoneNumber.TryFromE164(row.NormalizedPhoneNumber, out var number) ? number : default)
            .Where(number => number.HasValue)
            .Distinct()];
    }
}
