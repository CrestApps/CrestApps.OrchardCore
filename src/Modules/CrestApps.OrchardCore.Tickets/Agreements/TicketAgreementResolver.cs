using CrestApps.Core;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Records;
using OrchardCore.Modules;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;

namespace CrestApps.OrchardCore.Tickets.Agreements;

/// <summary>
/// Finds the agreements tickets work under: those in force with ticket terms.
/// </summary>
internal sealed class TicketAgreementResolver : ITicketAgreementResolver
{
    private readonly IAgreementBalanceService _balances;
    private readonly IAgreementManager _agreements;
    private readonly IAgreementCoverageService _coverage;
    private readonly IAgreementShapeState _shapeState;
    private readonly ILocalClock _localClock;
    private readonly IClock _clock;

    public TicketAgreementResolver(IAgreementBalanceService balances, IAgreementManager agreements)
    {
        _balances = balances;
        _agreements = agreements;
    }

    // The coverage service decides once Agreements registers it: the most specific agreement covering the ticket wins
    // (plan M09 D rule 2); without it, the earliest agreement whose ticket terms cover the ticket, as before.
    public TicketAgreementResolver(IAgreementBalanceService balances, IAgreementManager agreements, IAgreementCoverageService coverage, IAgreementShapeState shapeState, ILocalClock localClock, IClock clock)
        : this(balances, agreements)
    {
        _coverage = coverage;
        _shapeState = shapeState;
        _localClock = localClock;
        _clock = clock;
    }

    /// <inheritdoc/>
    public async Task<TicketAgreementInfo> FindForNewTicketAsync(string accountId, string deskId, string contentType, CancellationToken cancellationToken = default)
    {
        // Until the ticket terms are written as coverage rules and checked, they still decide for an account that has any:
        // the earliest agreement whose terms cover the ticket, or none, so an upgrade changes no ticket on its way. An
        // account without ticket terms never had an agreement chosen here, and reads the coverage rules at once.
        if (_coverage is not null && (await _shapeState.CoverageVerifiedAsync() || !await HasTermsAsync(accountId, cancellationToken)))
        {
            var today = DateOnly.FromDateTime((await _localClock.ConvertToLocalAsync(new DateTimeOffset(DateTime.SpecifyKind(_clock.UtcNow, DateTimeKind.Utc)))).DateTime);
            var decision = await _coverage.ResolveAsync(new CoverageRequest
            {
                AccountId = accountId,
                WorkDate = today,
                Subject = new RecordRef(TicketsConstants.RecordKind, "new"),
                SubjectValues =
                {
                    [TicketCoverageFilters.Desk] = deskId,
                    [TicketCoverageFilters.TicketType] = contentType,
                },
            }, cancellationToken);

            return string.IsNullOrEmpty(decision.AgreementId) || await _agreements.FindByIdAsync(decision.AgreementId, cancellationToken) is not { } covering
                ? null
                : Info(covering, TermsOf(covering) ?? new TicketAgreementTerms());
        }

        return await FindByTermsAsync(accountId, deskId, contentType, cancellationToken);
    }

    private async Task<bool> HasTermsAsync(string accountId, CancellationToken cancellationToken)
        => (await _balances.ListInForceAsync(accountId, cancellationToken: cancellationToken)).Any(agreement => TermsOf(agreement) is not null);

    private async Task<TicketAgreementInfo> FindByTermsAsync(string accountId, string deskId, string contentType, CancellationToken cancellationToken)
    {
        foreach (var agreement in await _balances.ListInForceAsync(accountId, cancellationToken: cancellationToken))
        {
            if (TermsOf(agreement) is { } terms && terms.Covers(deskId, contentType))
            {
                return Info(agreement, terms);
            }
        }

        return null;
    }

    /// <inheritdoc/>
    public async Task<TicketAgreementInfo> FindAsync(string agreementId, CancellationToken cancellationToken = default)
        => string.IsNullOrEmpty(agreementId) || await _agreements.FindByIdAsync(agreementId, cancellationToken) is not { } agreement
            ? null
            : Info(agreement, TermsOf(agreement) ?? new TicketAgreementTerms());

    /// <inheritdoc/>
    public async Task<IReadOnlyList<TicketAgreementInfo>> ListForAccountAsync(string accountId, CancellationToken cancellationToken = default)
        => [.. (await _balances.ListInForceAsync(accountId, cancellationToken: cancellationToken))
            .Select(agreement => Info(agreement, TermsOf(agreement) ?? new TicketAgreementTerms()))];

    private static TicketAgreementTerms TermsOf(Agreement agreement)
        => agreement.TryGet<TicketAgreementTerms>(out var terms) ? terms : null;

    private static TicketAgreementInfo Info(Agreement agreement, TicketAgreementTerms terms)
        => new(agreement.ItemId, agreement.Number, agreement.Name, agreement.AccountId, string.IsNullOrEmpty(terms.ServiceLevelPolicyId) ? null : terms.ServiceLevelPolicyId);
}
