using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;

namespace CrestApps.OrchardCore.Agreements.Core.Services;

/// <summary>
/// A source of an agreement's revenue or costs for its profitability, such as the invoices of its recurring plan or the
/// cost of the time spent under it. Modules register theirs as scoped services.
/// </summary>
public interface IAgreementProfitabilitySource
{
    /// <summary>
    /// Adds the agreement's revenue and costs the source knows to the input.
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <param name="input">The input, with its currency and period set.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task ContributeAsync(Agreement agreement, AgreementProfitabilityInput input, CancellationToken cancellationToken = default);
}

/// <summary>
/// Gives an agreement's profitability for a period (the read model analytics reads): every registered source adds what
/// it knows, then <see cref="AgreementProfitabilityCalculator"/> computes it. Callers check
/// <see cref="AgreementsPermissions.ViewAgreementFinancials"/>.
/// </summary>
public sealed class AgreementProfitabilityService
{
    private readonly IAgreementManager _agreements;
    private readonly IEnumerable<IAgreementProfitabilitySource> _sources;

    /// <summary>
    /// Initializes a new instance of the <see cref="AgreementProfitabilityService"/> class.
    /// </summary>
    /// <param name="agreements">The agreements.</param>
    /// <param name="sources">The sources.</param>
    public AgreementProfitabilityService(IAgreementManager agreements, IEnumerable<IAgreementProfitabilitySource> sources)
    {
        _agreements = agreements;
        _sources = sources;
    }

    /// <summary>
    /// Computes an agreement's profitability.
    /// </summary>
    /// <param name="agreementId">The agreement.</param>
    /// <param name="periodStart">The period's first day.</param>
    /// <param name="periodEnd">The period's last day.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The profitability, or <see langword="null"/> when the agreement isn't found.</returns>
    public async Task<AgreementProfitability> GetAsync(string agreementId, DateOnly periodStart, DateOnly periodEnd, CancellationToken cancellationToken = default)
    {
        if (await _agreements.FindByIdAsync(agreementId, cancellationToken) is not { } agreement)
        {
            return null;
        }

        var input = new AgreementProfitabilityInput
        {
            Currency = agreement.Currency,
            PeriodStart = periodStart,
            PeriodEnd = periodEnd,
        };

        foreach (var source in _sources)
        {
            await source.ContributeAsync(agreement, input, cancellationToken);
        }

        return AgreementProfitabilityCalculator.Calculate(input);
    }
}
