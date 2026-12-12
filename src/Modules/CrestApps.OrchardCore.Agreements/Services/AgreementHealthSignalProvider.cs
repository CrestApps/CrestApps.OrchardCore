using System.Security.Claims;
using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Accounts.Services;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Agreements.Services;

/// <summary>
/// The account health signals of agreements (plan M04, WP06-T10): how much of their entitlements the account's agreements
/// in force have used this period, and whether one ends soon without renewing on its own. Only users who may see
/// agreements get them.
/// </summary>
internal sealed class AgreementHealthSignalProvider : IAccountHealthSignalProvider
{
    /// <summary>
    /// The consumption signal's key.
    /// </summary>
    public const string ConsumptionKey = "AgreementConsumption";

    /// <summary>
    /// The renewal signal's key.
    /// </summary>
    public const string RenewalKey = "AgreementRenewal";

    // An agreement ending within these days without renewing on its own lowers the renewal signal.
    private const int RenewalWindowDays = 60;

    private readonly IAgreementBalanceService _balances;
    private readonly IAuthorizationService _authorizationService;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    public AgreementHealthSignalProvider(IAgreementBalanceService balances, IAuthorizationService authorizationService, IClock clock, IStringLocalizer<AgreementHealthSignalProvider> stringLocalizer)
    {
        _balances = balances;
        _authorizationService = authorizationService;
        _clock = clock;
        S = stringLocalizer;
    }

    public IReadOnlyList<AccountHealthSignalDescriptor> Describe()
        =>
        [
            new(ConsumptionKey, S["Agreement consumption"]),
            new(RenewalKey, S["Agreement renewal"]),
        ];

    public async Task<IReadOnlyList<AccountHealthSignal>> GetSignalsAsync(string accountId, ClaimsPrincipal viewer, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(accountId) || viewer is null || !await _authorizationService.AuthorizeAsync(viewer, AgreementsPermissions.ViewAgreements))
        {
            return [];
        }

        var agreements = await _balances.ListInForceAsync(accountId, cancellationToken: cancellationToken);

        if (agreements.Count == 0)
        {
            return [];
        }

        var signals = new List<AccountHealthSignal>();
        var shares = new List<double>();

        foreach (var agreement in agreements)
        {
            foreach (var balance in await _balances.GetEntitlementBalancesAsync(agreement, cancellationToken: cancellationToken))
            {
                if (balance.Entitlement.Kind != EntitlementKind.Unlimited && balance.Current is { } current && current.Available > 0)
                {
                    shares.Add(current.UsedShare);
                }
            }
        }

        if (shares.Count > 0)
        {
            var worst = shares.Max();
            signals.Add(new AccountHealthSignal(ConsumptionKey, S["Agreement consumption"], ConsumptionScore(worst), S["The most used entitlement is at {0:0}% of this period.", worst * 100]));
        }

        var ending = agreements
            .Where(agreement => agreement.EndDate is not null && agreement.RenewalPolicy?.AutoRenew != true)
            .Select(agreement => (Agreement: agreement, DaysLeft: agreement.EndDate.Value.DayNumber - AgreementPeriods.DayOf(agreement, _clock.UtcNow).DayNumber))
            .OrderBy(pair => pair.DaysLeft)
            .FirstOrDefault();

        signals.Add(ending.Agreement is null || ending.DaysLeft > RenewalWindowDays
            ? new AccountHealthSignal(RenewalKey, S["Agreement renewal"], 100, S["No agreement ends in the next {0} days without renewing.", RenewalWindowDays])
            : new AccountHealthSignal(RenewalKey, S["Agreement renewal"], RenewalScore(ending.DaysLeft), S["{0} ends in {1} days and doesn't renew on its own.", ending.Agreement.Number, ending.DaysLeft]));

        return signals;
    }

    /// <summary>
    /// Scores consumption: full up to 80% of the period, falling to none at 130%.
    /// </summary>
    /// <param name="share">The share used.</param>
    /// <returns>The score, 0 to 100.</returns>
    internal static int ConsumptionScore(double share)
        => (int)Math.Clamp(Math.Round(100 - (Math.Max(0, (share * 100) - 80) * 2), MidpointRounding.AwayFromZero), 0, 100);

    /// <summary>
    /// Scores an agreement ending without renewing: falling from full at 60 days to none on its last day.
    /// </summary>
    /// <param name="daysLeft">The days left.</param>
    /// <returns>The score, 0 to 100.</returns>
    internal static int RenewalScore(int daysLeft)
        => (int)Math.Clamp(Math.Round(daysLeft * 100.0 / RenewalWindowDays, MidpointRounding.AwayFromZero), 0, 100);
}
