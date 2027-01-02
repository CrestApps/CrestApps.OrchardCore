using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Currencies;
using CrestApps.OrchardCore.ExchangeRates.Services;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.Kpis;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DataSources;

namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Services;

/// <summary>
/// Converts amounts to the reporting currency at the rate of their day, and counts the amounts of each data set and
/// currency it has no rate for.
/// </summary>
internal sealed class KpiMoneyConverter
{
    private readonly ProfessionalServicesKpiData _data;
    private readonly IExchangeRateService _rates;
    private readonly Dictionary<(string Currency, DateOnly Date), decimal?> _cache = [];
    private readonly Dictionary<(string Source, string DataSet, string Currency), int> _missing = [];

    public KpiMoneyConverter(ProfessionalServicesKpiData data, IExchangeRateService rates)
    {
        _data = data;
        _rates = rates;
    }

    public static bool Same(string currency, string other)
        => !string.IsNullOrEmpty(currency) && string.Equals(currency, other, StringComparison.OrdinalIgnoreCase);

    // An amount of the reporting currency, rounded to its minor unit.
    public decimal Round(decimal amount)
        => CurrencyScale.Round(amount, _data.Currency);

    // What one unit of the currency was worth in the reporting currency on a day: 1 for the same currency (or an
    // amount without a currency, or no reporting currency), null when no rate is known.
    public async Task<decimal?> RateAsync(string currency, DateOnly date, string source, string dataSet, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(currency) || string.IsNullOrEmpty(_data.Currency) || Same(currency, _data.Currency))
        {
            return 1;
        }

        var key = (currency.ToUpperInvariant(), date);

        if (!_cache.TryGetValue(key, out var rate))
        {
            rate = _rates is null ? null : (await _rates.GetRateAsync(currency, _data.Currency, date, cancellationToken))?.Rate;
            _cache[key] = rate;
        }

        if (rate is null)
        {
            var missing = (source, dataSet, currency.ToUpperInvariant());
            _missing[missing] = _missing.GetValueOrDefault(missing) + 1;
        }

        return rate;
    }

    public async Task<decimal?> ConvertAsync(decimal amount, string currency, DateOnly date, string source, string dataSet, CancellationToken cancellationToken)
        => await RateAsync(currency, date, source, dataSet, cancellationToken) is { } rate
            ? (rate == 1 ? amount : Round(amount * rate))
            : null;

    public void AddIssues()
    {
        foreach (var ((source, dataSet, currency), count) in _missing.OrderBy(pair => pair.Key.DataSet, StringComparer.Ordinal).ThenBy(pair => pair.Key.Currency, StringComparer.Ordinal))
        {
            _data.Issues.Add(new KpiDataIssue(source, dataSet, KpiDataIssueKind.NoExchangeRate, currency, count));
        }
    }
}
