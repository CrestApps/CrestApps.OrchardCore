using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.PaymentAuthorizations.Core.Services;
using CrestApps.OrchardCore.PaymentAuthorizations.Models;
using CrestApps.OrchardCore.PaymentAuthorizations.Services;
using CrestApps.OrchardCore.Signatures.Models;

namespace CrestApps.OrchardCore.Tests.BankDebits;

/// <summary>
/// Authorizations and the charges counted on them, held in memory and matched by the module's own rules.
/// </summary>
internal sealed class InMemoryPaymentAuthorizationService : IPaymentAuthorizationService
{
    private readonly Func<DateOnly> _today;

    public InMemoryPaymentAuthorizationService(Func<DateOnly> today)
    {
        _today = today;
    }

    public List<PaymentAuthorization> Authorizations { get; } = [];

    /// <summary>
    /// Gets the authorization each charge key is counted on.
    /// </summary>
    public Dictionary<string, string> Uses { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets what was asked to be authorized.
    /// </summary>
    public List<PaymentAuthorizationCreate> Requests { get; } = [];

    /// <summary>
    /// Whether the charges this period allows are used up.
    /// </summary>
    public bool IsLimitReached { get; set; }

    public Task<PaymentAuthorizationResult> RequestAsync(PaymentAuthorizationCreate request, CancellationToken cancellationToken = default)
    {
        Requests.Add(request);

        return Task.FromResult(new PaymentAuthorizationResult { SignUrl = "/sign/1" });
    }

    public Task<PaymentAuthorization> FindAsync(string authorizationId, CancellationToken cancellationToken = default)
        => Task.FromResult(Authorizations.FirstOrDefault(authorization => authorization.ItemId == authorizationId));

    public Task<IReadOnlyList<PaymentAuthorization>> ListForPayersAsync(IEnumerable<PartyRef> payers, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<PaymentAuthorization>>([.. Authorizations.Where(authorization => payers.Contains(authorization.Payer))]);

    public Task<PaymentAuthorization> GetActiveForAsync(PaymentAuthorizationQuery charge, CancellationToken cancellationToken = default)
        => Task.FromResult(PaymentAuthorizationMatcher.InOrder(Authorizations.Where(authorization => PaymentAuthorizationMatcher.Covers(authorization, charge, _today()))).FirstOrDefault());

    public async Task<PaymentAuthorizationReservation> ReserveAsync(PaymentAuthorizationQuery charge, string chargeKey, CancellationToken cancellationToken = default)
    {
        var authorization = Uses.TryGetValue(chargeKey, out var id)
            ? Authorizations.FirstOrDefault(candidate => candidate.ItemId == id && PaymentAuthorizationMatcher.Covers(candidate, charge, _today()))
            : await GetActiveForAsync(charge, cancellationToken);

        if (authorization is null)
        {
            return new PaymentAuthorizationReservation();
        }

        if (IsLimitReached)
        {
            return new PaymentAuthorizationReservation { IsLimitReached = true };
        }

        Uses[chargeKey] = authorization.ItemId;

        return new PaymentAuthorizationReservation
        {
            Authorization = authorization,
            Use = new PaymentAuthorizationUse { AuthorizationId = authorization.ItemId, ChargeKey = chargeKey, Amount = charge.Amount, Currency = charge.Currency },
        };
    }

    public Task<bool> ReleaseAsync(string authorizationId, string chargeKey, CancellationToken cancellationToken = default)
        => Task.FromResult(Uses.TryGetValue(chargeKey, out var id) && id == authorizationId && Uses.Remove(chargeKey));

    public Task<bool> RecordLinkShownAsync(string authorizationId, string userId, CancellationToken cancellationToken = default)
        => throw new NotSupportedException();

    public Task<PaymentAuthorizationResult> RecordAsync(SignatureRequest signed, CancellationToken cancellationToken = default)
        => throw new NotSupportedException();

    public Task<PaymentAuthorizationResult> RecordNotSignedAsync(SignatureRequest closed, CancellationToken cancellationToken = default)
        => throw new NotSupportedException();

    public Task<PaymentAuthorizationResult> RevokeAsync(PaymentAuthorizationRevoke revoke, CancellationToken cancellationToken = default)
    {
        var authorization = Authorizations.Single(candidate => candidate.ItemId == revoke.AuthorizationId);

        authorization.Status = PaymentAuthorizationStatus.Revoked;
        authorization.EndReason = revoke.Reason;

        return Task.FromResult(new PaymentAuthorizationResult { Authorization = authorization });
    }
}
