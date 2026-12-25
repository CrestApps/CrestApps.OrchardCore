using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Rates;
using CrestApps.OrchardCore.Rates.Services;
using CrestApps.OrchardCore.Records;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Invoicing.Estimates;

/// <summary>
/// Prices the labor lines of a draft estimate from the rate cards (plan M10): the bill rate of an hour of the line's work
/// role and stage, for the estimate's customer, on its date, in its currency. A price typed over the one the rate cards
/// gave is kept; clearing it prices the line again.
/// </summary>
internal sealed class RatesEstimateLinePricer : IEstimateLinePricer
{
    private readonly IRateResolver _rates;
    private readonly ILocalClock _localClock;

    public RatesEstimateLinePricer(IRateResolver rates, ILocalClock localClock)
    {
        _rates = rates;
        _localClock = localClock;
    }

    public async Task PriceAsync(Estimate estimate, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(estimate);

        DateOnly? today = null;

        foreach (var line in estimate.Lines ?? [])
        {
            if (line is not { Kind: DocumentLineKind.Labor } || string.IsNullOrEmpty(line.EstimateOptions?.WorkRoleId))
            {
                continue;
            }

            var options = line.EstimateOptions;

            // A typed price that is not the one the rate cards gave last time overrides them.
            if (line.UnitPrice != 0m && options.RatedUnitPrice != line.UnitPrice)
            {
                continue;
            }

            today ??= estimate.IssueDate ?? DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime);

            var party = estimate.BillTo?.Party ?? default;
            var resolution = await _rates.ResolveAsync(new RateRequest
            {
                Date = today,
                WorkRoleId = options.WorkRoleId,
                TimeStageId = options.TimeStageId,
                StageBillable = true,
                Party = party.IsEmpty ? default : new RecordRef(party.Kind, party.Id),
                Currency = string.IsNullOrWhiteSpace(estimate.Currency) ? null : estimate.Currency.Trim().ToUpperInvariant(),
            }, cancellationToken);

            if (!resolution.Succeeded || resolution.BillRate is null)
            {
                continue;
            }

            line.UnitPrice = resolution.BillRate.Amount;
            line.Unit ??= "h";
            options.RatedUnitPrice = resolution.BillRate.Amount;
            options.RateCardId = resolution.SourceCardId;
        }
    }
}

/// <summary>
/// Prices the labor lines of estimates from the rate cards when Rates is on.
/// </summary>
[Feature(InvoicingConstants.Features.Estimates)]
[RequireFeatures(RatesConstants.Features.Rates)]
public sealed class EstimateRatesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddEstimateLinePricer<RatesEstimateLinePricer>();
}
