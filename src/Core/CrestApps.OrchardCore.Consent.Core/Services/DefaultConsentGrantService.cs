using System.Globalization;
using CrestApps.Core;
using CrestApps.Core.Security;
using CrestApps.OrchardCore.Consent.Core.Indexes;
using CrestApps.OrchardCore.Consent.Grants;
using CrestApps.OrchardCore.Emails;
using CrestApps.OrchardCore.PhoneNumbers;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.Consent.Core.Services;

/// <summary>
/// Keeps the consents in the site's database.
/// </summary>
public sealed class DefaultConsentGrantService : IConsentGrantService
{
    /// <summary>
    /// The purpose network addresses of consents are kept for.
    /// </summary>
    public const string AddressPurpose = "Consent.Grants";

    private const int MaximumPerAddress = 200;

    // A clock that is a little ahead doesn't make a consent one of the future.
    private static readonly TimeSpan _clockTolerance = TimeSpan.FromMinutes(5);

    private readonly ISession _session;
    private readonly IRemoteAddressProtector _addresses;
    private readonly IEnumerable<IConsentTermSource> _terms;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="DefaultConsentGrantService"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="addresses">The protector of network addresses.</param>
    /// <param name="terms">The sources of how long an implied consent lasts.</param>
    /// <param name="clock">The clock.</param>
    public DefaultConsentGrantService(
        ISession session,
        IRemoteAddressProtector addresses,
        IEnumerable<IConsentTermSource> terms,
        IClock clock)
    {
        _session = session;
        _addresses = addresses;
        _terms = terms;
        _clock = clock;
    }

    /// <inheritdoc/>
    public async Task<ConsentGrantResult> RecordAsync(ConsentGrantRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var endsUtc = await GetEndAsync(request, cancellationToken);
        var problems = Validate(request, endsUtc);

        if (problems.Count > 0)
        {
            return new ConsentGrantResult { Problems = problems };
        }

        var grant = Create(request, endsUtc);
        var existing = await _session
            .Query<ConsentGrant, ConsentGrantIndex>(index => index.GrantKey == grant.Key)
            .FirstOrDefaultAsync(cancellationToken);

        if (existing is not null)
        {
            return new ConsentGrantResult { Grant = existing };
        }

        await _session.SaveAsync(grant, cancellationToken: cancellationToken);

        return new ConsentGrantResult { Grant = grant, IsNew = true };
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<ConsentGrantProblem>> ValidateAsync(ConsentGrantRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        return Validate(request, await GetEndAsync(request, cancellationToken));
    }

    /// <inheritdoc/>
    public async Task<ConsentGrant> GetAsync(string id, CancellationToken cancellationToken = default)
        => string.IsNullOrEmpty(id)
            ? null
            : await _session
                .Query<ConsentGrant, ConsentGrantIndex>(index => index.ItemId == id)
                .FirstOrDefaultAsync(cancellationToken);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<ConsentGrant>> FindAsync(string address, CancellationToken cancellationToken = default)
    {
        var normalized = NormalizeAny(address);

        if (normalized is null)
        {
            return [];
        }

        var grants = await _session
            .Query<ConsentGrant, ConsentGrantIndex>(index => index.Address == normalized)
            .OrderByDescending(index => index.GivenUtc)
            .ThenByDescending(index => index.DocumentId)
            .Take(MaximumPerAddress)
            .ListAsync(cancellationToken);

        return [.. grants];
    }

    /// <inheritdoc/>
    public async Task<ConsentGrantPage> ListAsync(ConsentGrantQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var records = _session.Query<ConsentGrant, ConsentGrantIndex>();
        var now = _clock.UtcNow;

        if (!string.IsNullOrWhiteSpace(query.Address))
        {
            var address = NormalizeAny(query.Address);
            records = records.Where(index => index.Address == address);
        }

        if (!string.IsNullOrEmpty(query.Channel))
        {
            var channel = query.Channel;
            records = records.Where(index => index.Channel == channel);
        }

        records = query.State switch
        {
            ConsentGrantState.Active => records.Where(index => !index.IsRevoked && index.EndsUtc > now),
            ConsentGrantState.Ended => records.Where(index => !index.IsRevoked && index.EndsUtc <= now),
            ConsentGrantState.Revoked => records.Where(index => index.IsRevoked),
            _ => records,
        };

        var count = await records.CountAsync(cancellationToken);
        var grants = await records
            .OrderByDescending(index => index.GivenUtc)
            .ThenByDescending(index => index.DocumentId)
            .Skip(query.Skip)
            .Take(query.Take)
            .ListAsync(cancellationToken);

        return new ConsentGrantPage { Grants = [.. grants], Count = count };
    }

    /// <inheritdoc/>
    public async Task<bool> RevokeAsync(string id, string reason, string userId = null, CancellationToken cancellationToken = default)
    {
        var grant = await GetAsync(id, cancellationToken);

        if (grant is null || grant.RevokedUtc is not null)
        {
            return false;
        }

        var counted = grant.GetState(_clock.UtcNow) == ConsentGrantState.Active;

        grant.RevokedUtc = _clock.UtcNow;
        grant.RevokedByUserId = userId;
        grant.RevocationReason = Trim(reason);

        await _session.SaveAsync(grant, cancellationToken: cancellationToken);

        return counted;
    }

    private async Task<DateTime?> GetEndAsync(ConsentGrantRequest request, CancellationToken cancellationToken)
    {
        if (request.EndsUtc is not null || request.Kind != ConsentGrantKind.Implied || request.GivenUtc is null || string.IsNullOrWhiteSpace(request.Basis))
        {
            return request.EndsUtc;
        }

        DateTime? earliest = null;

        foreach (var source in _terms)
        {
            if (await source.GetEndAsync(request, cancellationToken) is { } end && (earliest is null || end < earliest))
            {
                earliest = end;
            }
        }

        return earliest;
    }

    private List<ConsentGrantProblem> Validate(ConsentGrantRequest request, DateTime? endsUtc)
    {
        var problems = new List<ConsentGrantProblem>();
        var isImplied = request.Kind == ConsentGrantKind.Implied;

        Add(ConsentGrantProblem.Channel, FindChannel(request.Channel) is null);
        Add(ConsentGrantProblem.Address, FindChannel(request.Channel) is { } channel && Normalize(channel, request.Address) is null);
        Add(ConsentGrantProblem.Purpose, Clean(request.Purposes).Length == 0);
        Add(ConsentGrantProblem.Wording, !isImplied && string.IsNullOrWhiteSpace(request.Wording));
        Add(ConsentGrantProblem.Basis, isImplied && string.IsNullOrWhiteSpace(request.Basis));
        Add(ConsentGrantProblem.Method, !isImplied && string.IsNullOrWhiteSpace(request.Method));
        Add(ConsentGrantProblem.Given, request.GivenUtc is null || request.GivenUtc == default(DateTime));
        Add(ConsentGrantProblem.GivenInTheFuture, request.GivenUtc > _clock.UtcNow + _clockTolerance);
        Add(ConsentGrantProblem.End, isImplied && !string.IsNullOrWhiteSpace(request.Basis) && request.GivenUtc is not null && endsUtc is null);
        Add(ConsentGrantProblem.EndsBeforeGiven, endsUtc <= request.GivenUtc);

        return problems;

        void Add(ConsentGrantProblem problem, bool applies)
        {
            if (applies)
            {
                problems.Add(problem);
            }
        }
    }

    private ConsentGrant Create(ConsentGrantRequest request, DateTime? endsUtc)
    {
        var channel = FindChannel(request.Channel);
        var wording = request.Wording?.Trim();
        var givenUtc = DateTime.SpecifyKind(request.GivenUtc.Value, DateTimeKind.Utc);

        var grant = new ConsentGrant
        {
            ItemId = UniqueId.GenerateId(),
            Channel = channel,
            Address = Normalize(channel, request.Address),
            ContactKind = Trim(request.ContactKind),
            ContactId = Trim(request.ContactId),
            Kind = request.Kind,
            Basis = request.Kind == ConsentGrantKind.Implied ? Trim(request.Basis) : null,
            Purposes = Clean(request.Purposes),
            // The technologies are what the wording names, and an implied consent has none.
            Technologies = request.Kind == ConsentGrantKind.Implied ? [] : Clean(request.Technologies),
            Seller = Trim(request.Seller),
            Method = request.Kind == ConsentGrantKind.Implied ? ConsentGrantMethods.Implied : Trim(request.Method),
            WordingSha256 = ConsentWording.Hash(wording),
            EvidenceLocation = Trim(request.EvidenceLocation),
            GivenUtc = givenUtc,
            EndsUtc = endsUtc is null ? null : DateTime.SpecifyKind(endsUtc.Value, DateTimeKind.Utc),
            Source = Trim(request.Source),
            CreatedUtc = _clock.UtcNow,
            Evidence = new ConsentEvidence
            {
                Text = wording,
                Form = Trim(request.Form),
                AgreedUtc = givenUtc,
                SignUpAddress = string.IsNullOrWhiteSpace(request.NetworkAddress)
                    ? null
                    : _addresses.Store(AddressPurpose, request.NetworkAddress.Trim(), RemoteAddressStorageMode.Encrypted),
                SignUpUserAgent = Trim(request.UserAgent),
                AddedByUserId = Trim(request.UserId),
            },
        };

        grant.Key = ConsentWording.Hash(string.Join(
            '\u001f',
            grant.Channel,
            grant.Address,
            grant.Kind.ToString(),
            grant.Basis,
            string.Join(',', grant.Purposes),
            grant.Seller?.ToUpperInvariant(),
            grant.WordingSha256,
            grant.GivenUtc.ToString("O", CultureInfo.InvariantCulture)));

        return grant;
    }

    private static string FindChannel(string channel)
        => ConsentChannels.All.FirstOrDefault(known => string.Equals(known, channel?.Trim(), StringComparison.OrdinalIgnoreCase));

    private static string Normalize(string channel, string address)
    {
        if (string.Equals(channel, ConsentChannels.Email, StringComparison.Ordinal))
        {
            return EmailAddresses.IsValid(address) ? EmailAddresses.Normalize(address) : null;
        }

        return PhoneNumber.TryFromE164(address?.Trim(), out var number) && number.HasValue ? number.Value : null;
    }

    private static string NormalizeAny(string address)
    {
        if (string.IsNullOrWhiteSpace(address))
        {
            return null;
        }

        return address.Contains('@', StringComparison.Ordinal)
            ? EmailAddresses.Normalize(address)
            : ConsentAddresses.Normalize(ConsentChannels.Phone, address);
    }

    private static string[] Clean(string[] values)
        => [.. (values ?? [])
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.Ordinal)];

    private static string Trim(string value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
