using CrestApps.Core.Services;
using CrestApps.OrchardCore.Customers.Core;
using CrestApps.OrchardCore.Customers.Indexes;
using CrestApps.OrchardCore.Customers.Models;
using CrestApps.OrchardCore.Numbering;
using CrestApps.OrchardCore.YesSql.Core.Services;
using OrchardCore;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.Customers.Services;

/// <summary>
/// Persists customers' referral links.
/// </summary>
public interface IReferralStore : ICatalog<ReferralProfile>
{
    Task<ReferralProfile> FindByCustomerAsync(string customerId, CancellationToken cancellationToken = default);

    Task<ReferralProfile> FindByCodeAsync(string code, CancellationToken cancellationToken = default);
}

/// <summary>
/// The default YesSql-backed <see cref="IReferralStore"/>.
/// </summary>
public sealed class ReferralStore : DocumentCatalog<ReferralProfile, ReferralProfileIndex>, IReferralStore
{
    protected override bool CheckConcurrency => true;

    public ReferralStore(ISession session, IClock clock)
        : base(session, clock)
    {
        CollectionName = CustomersConstants.CollectionName;
    }

    public Task<ReferralProfile> FindByCustomerAsync(string customerId, CancellationToken cancellationToken = default)
        => string.IsNullOrEmpty(customerId)
            ? Task.FromResult<ReferralProfile>(null)
            : Session.Query<ReferralProfile, ReferralProfileIndex>(index => index.CustomerId == customerId, collection: CollectionName).FirstOrDefaultAsync(cancellationToken);

    public Task<ReferralProfile> FindByCodeAsync(string code, CancellationToken cancellationToken = default)
    {
        code = code?.Trim().ToUpperInvariant();

        return string.IsNullOrEmpty(code) || code.Length > 16
            ? Task.FromResult<ReferralProfile>(null)
            : Session.Query<ReferralProfile, ReferralProfileIndex>(index => index.Code == code, collection: CollectionName).FirstOrDefaultAsync(cancellationToken);
    }
}

/// <summary>
/// Gives customers their referral link.
/// </summary>
public sealed class ReferralService
{
    /// <summary>
    /// The cookie a referral link keeps its code in until the friend checks out.
    /// </summary>
    public const string CookieName = "orchard-referral";

    private readonly IReferralStore _store;
    private readonly ISession _session;

    public ReferralService(IReferralStore store, ISession session)
    {
        _store = store;
        _session = session;
    }

    /// <summary>
    /// Returns the customer's referral link, made the first time it's asked for.
    /// </summary>
    public async Task<ReferralProfile> GetOrCreateAsync(string customerId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(customerId);

        if (await _store.FindByCustomerAsync(customerId, cancellationToken) is { } existing)
        {
            return existing;
        }

        string code;

        do
        {
            code = ReadableCodes.Generate(8);
        }
        while (await _store.FindByCodeAsync(code, cancellationToken) is not null);

        var profile = new ReferralProfile { ItemId = IdGenerator.GenerateId(), CustomerId = customerId, Code = code };

        await _store.CreateAsync(profile, cancellationToken);
        await _session.SaveChangesAsync(cancellationToken);

        return profile;
    }

    /// <summary>
    /// Gets the referral link a customer shares with friends, on the site the request is for.
    /// </summary>
    /// <param name="request">The request the link is built for.</param>
    /// <param name="code">The customer's referral code.</param>
    /// <returns>The absolute link.</returns>
    public static string GetLink(Microsoft.AspNetCore.Http.HttpRequest request, string code)
    {
        ArgumentNullException.ThrowIfNull(request);

        return $"{request.Scheme}://{request.Host}{request.PathBase}/refer/{code}";
    }
}
