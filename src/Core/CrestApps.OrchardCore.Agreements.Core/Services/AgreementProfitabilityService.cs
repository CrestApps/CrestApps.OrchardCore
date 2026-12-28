using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Currencies;
using CrestApps.OrchardCore.ExchangeRates.Services;

namespace CrestApps.OrchardCore.Agreements.Core.Services;

/// <summary>
/// A source of an agreement's revenue or costs for its profitability, such as the invoices of its recurring plan or the
/// cost of the time spent under it. Modules register theirs as scoped services.
/// </summary>
public interface IAgreementProfitabilitySource
{
    /// <summary>
    /// Adds the agreement's revenue and costs the source knows to the input, each with its day and in the currency it
    /// was billed or spent in: what isn't in the agreement's currency is converted at the rate of its day afterwards.
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <param name="input">The input, with its currency and period set.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task ContributeAsync(Agreement agreement, AgreementProfitabilityInput input, CancellationToken cancellationToken = default);
}

/// <summary>
/// Gives an agreement's profitability for a period (the read model analytics reads): every registered source adds what
/// it knows, amounts in another currency than the agreement's are converted at the exchange rate of their day, then
/// <see cref="AgreementProfitabilityCalculator"/> computes it. Without a rate for one, the result is its
/// <c>currency-mismatch</c> error rather than a figure with an amount missing. Callers check
/// <see cref="AgreementsPermissions.ViewAgreementFinancials"/>.
/// </summary>
public sealed class AgreementProfitabilityService
{
    private readonly IAgreementManager _agreements;
    private readonly IEnumerable<IAgreementProfitabilitySource> _sources;
    private readonly IExchangeRateService _exchangeRates;

    /// <summary>
    /// Initializes a new instance of the <see cref="AgreementProfitabilityService"/> class.
    /// </summary>
    /// <param name="agreements">The agreements.</param>
    /// <param name="sources">The sources.</param>
    /// <param name="exchangeRates">The exchange rates, or <see langword="null"/> without Exchange Rates.</param>
    public AgreementProfitabilityService(IAgreementManager agreements, IEnumerable<IAgreementProfitabilitySource> sources, IExchangeRateService exchangeRates = null)
    {
        _agreements = agreements;
        _sources = sources;
        _exchangeRates = exchangeRates;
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

        return AgreementProfitabilityCalculator.Calculate(await InAgreementCurrencyAsync(input, cancellationToken));
    }

    // Only what counts in the period is converted, so an old amount in a currency with no rate doesn't fail a period it
    // isn't in. An amount no rate is known for keeps its currency, which the calculator refuses.
    private async Task<AgreementProfitabilityInput> InAgreementCurrencyAsync(AgreementProfitabilityInput input, CancellationToken cancellationToken)
    {
        var rates = new Dictionary<(string Currency, DateOnly Day), decimal?>();
        var converted = new AgreementProfitabilityInput
        {
            Currency = input.Currency,
            PeriodStart = input.PeriodStart,
            PeriodEnd = input.PeriodEnd,
        };

        bool InPeriod(DateOnly day)
            => day >= input.PeriodStart && day <= input.PeriodEnd;

        async Task<decimal?> RateAsync(string currency, DateOnly day)
        {
            if (_exchangeRates is null
                || string.IsNullOrEmpty(input.Currency)
                || string.IsNullOrEmpty(currency)
                || string.Equals(currency, input.Currency, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            var key = (currency.ToUpperInvariant(), day);

            if (!rates.TryGetValue(key, out var rate))
            {
                rates[key] = rate = (await _exchangeRates.GetRateAsync(currency, input.Currency, day, cancellationToken))?.Rate;
            }

            return rate;
        }

        foreach (var item in input.Revenue.Where(item => InPeriod(item.Date)))
        {
            converted.Revenue.Add(await RateAsync(item.Currency, item.Date) is { } rate
                ? item with { Amount = CurrencyScale.Round(item.Amount * rate, input.Currency), Currency = input.Currency }
                : item);
        }

        // Cost rates keep their decimals: the calculator rounds each entry's cost.
        foreach (var item in input.Time.Where(item => InPeriod(item.Date)))
        {
            converted.Time.Add(await RateAsync(item.CostCurrency, item.Date) is { } rate
                ? item with { CostRate = item.CostRate * rate, CostCurrency = input.Currency }
                : item);
        }

        foreach (var item in input.Expenses.Where(item => InPeriod(item.Date)))
        {
            converted.Expenses.Add(await RateAsync(item.Currency, item.Date) is { } rate
                ? item with { Cost = CurrencyScale.Round(item.Cost * rate, input.Currency), Currency = input.Currency }
                : item);
        }

        foreach (var item in input.Parts.Where(item => InPeriod(item.Date)))
        {
            converted.Parts.Add(await RateAsync(item.Currency, item.Date) is { } rate
                ? item with { UnitCost = item.UnitCost * rate, Currency = input.Currency }
                : item);
        }

        return converted;
    }
}
