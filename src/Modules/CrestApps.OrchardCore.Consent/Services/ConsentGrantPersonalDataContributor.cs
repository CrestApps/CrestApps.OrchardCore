using System.Globalization;
using CrestApps.Core.Security;
using CrestApps.OrchardCore.Consent.Grants;
using CrestApps.OrchardCore.PersonalData;
using CrestApps.OrchardCore.PhoneNumbers;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.Consent.Services;

/// <summary>
/// Exports the consents a person gave, and on erasure withdraws them and takes the person out of them: the address
/// becomes a keyed hash, and the wording, the dates and the purposes stay as proof that earlier contacts were allowed.
/// </summary>
internal sealed class ConsentGrantPersonalDataContributor : IPersonalDataContributor
{
    public const string GrantKind = "ConsentGrant";

    private const string ErasureReason = "erasure";

    private readonly IConsentGrantService _grants;
    private readonly ISession _session;
    private readonly IKeyedHasher _hasher;
    private readonly IPhoneNumberService _phoneNumbers;
    private readonly IClock _clock;

    public ConsentGrantPersonalDataContributor(
        IConsentGrantService grants,
        ISession session,
        IKeyedHasher hasher,
        IPhoneNumberService phoneNumbers,
        IClock clock)
    {
        _grants = grants;
        _session = session;
        _hasher = hasher;
        _phoneNumbers = phoneNumbers;
        _clock = clock;
    }

    public async Task ExportAsync(PersonalDataExportContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        foreach (var grant in await FindAsync(context.Subject, cancellationToken))
        {
            var exported = context.Add(GrantKind, grant.ItemId, $"{string.Join(", ", grant.Purposes)} ({grant.Channel})", grant.GivenUtc);

            exported.Fields[nameof(ConsentGrant.Channel)] = grant.Channel;
            exported.Fields[nameof(ConsentGrant.Address)] = grant.Address;
            exported.Fields[nameof(ConsentGrant.Kind)] = grant.Kind.ToString();
            exported.Fields[nameof(ConsentGrant.Basis)] = grant.Basis;
            exported.Fields[nameof(ConsentGrant.Purposes)] = string.Join(", ", grant.Purposes);
            exported.Fields[nameof(ConsentGrant.Technologies)] = string.Join(", ", grant.Technologies);
            exported.Fields[nameof(ConsentGrant.Seller)] = grant.Seller;
            exported.Fields[nameof(ConsentGrant.Method)] = grant.Method;
            exported.Fields["Wording"] = grant.Evidence?.Text;
            exported.Fields["Form"] = grant.Evidence?.Form;
            exported.Fields["UserAgent"] = grant.Evidence?.SignUpUserAgent;
            exported.Fields[nameof(ConsentGrant.GivenUtc)] = Write(grant.GivenUtc);
            exported.Fields[nameof(ConsentGrant.EndsUtc)] = Write(grant.EndsUtc);
            exported.Fields[nameof(ConsentGrant.RevokedUtc)] = Write(grant.RevokedUtc);
        }
    }

    public async Task AnonymizeAsync(PersonalDataAnonymizeContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var erased = 0;

        foreach (var grant in await FindAsync(context.Subject, cancellationToken))
        {
            if (grant.RevokedUtc is null)
            {
                grant.RevokedUtc = _clock.UtcNow;
                grant.RevocationReason = ErasureReason;
            }

            grant.Address = _hasher.Hash("Consent.Address", grant.Address);
            grant.ContactKind = null;
            grant.ContactId = null;
            grant.EvidenceLocation = null;
            grant.Evidence.SignUpAddress = null;
            grant.Evidence.SignUpUserAgent = null;

            await _session.SaveAsync(grant, cancellationToken: cancellationToken);
            erased++;
        }

        context.Result.Count(GrantKind, erased);
    }

    private async Task<IReadOnlyCollection<ConsentGrant>> FindAsync(PersonalDataSubject subject, CancellationToken cancellationToken)
    {
        var found = new Dictionary<string, ConsentGrant>(StringComparer.Ordinal);

        foreach (var address in subject.Emails.Concat(subject.PhoneNumbers.Select(number => _phoneNumbers.TryFormatToE164(number, regionCode: null, out var formatted) ? formatted : number)))
        {
            foreach (var grant in await _grants.FindAsync(address, cancellationToken))
            {
                found[grant.ItemId] = grant;
            }
        }

        return found.Values;
    }

    private static string Write(DateTime? value)
        => value is null ? null : DateTime.SpecifyKind(value.Value, DateTimeKind.Utc).ToString("O", CultureInfo.InvariantCulture);
}
