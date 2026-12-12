using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Invoicing.Core.Services;

/// <summary>
/// The default <see cref="IEstimateMarginService"/>: the lines in the offer, one-time and one period of each recurring
/// line, against their unit costs, and the discounts against the list price, checked against the thresholds of
/// <see cref="EstimateApprovalSettings"/>.
/// </summary>
public sealed class DefaultEstimateMarginService : IEstimateMarginService
{
    private readonly ISiteService _siteService;

    internal readonly IStringLocalizer S;

    public DefaultEstimateMarginService(ISiteService siteService, IStringLocalizer<DefaultEstimateMarginService> stringLocalizer)
    {
        _siteService = siteService;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async Task<EstimateMargin> ComputeAsync(Estimate estimate, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(estimate);

        var margin = Compute(estimate);
        var settings = await _siteService.GetSettingsAsync<EstimateApprovalSettings>();

        if (settings.MinimumMarginPercent is { } minimum && margin.MarginPercent is { } percent && percent < minimum)
        {
            margin.Reasons.Add(S["The margin is {0}%, below the {1}% that needs no approval.", percent.ToString("0.##"), minimum.ToString("0.##")]);
        }

        if (settings.MaximumDiscountPercent is { } maximum && margin.DiscountPercent > maximum)
        {
            margin.Reasons.Add(S["The discount is {0}%, above the {1}% that needs no approval.", margin.DiscountPercent.ToString("0.##"), maximum.ToString("0.##")]);
        }

        return margin;
    }

    /// <summary>
    /// Works out the margin and the discount of a calculated estimate, without the thresholds.
    /// </summary>
    /// <param name="estimate">The estimate.</param>
    /// <returns>The margin.</returns>
    public static EstimateMargin Compute(Estimate estimate)
    {
        ArgumentNullException.ThrowIfNull(estimate);

        var margin = new EstimateMargin();

        foreach (var line in EstimateSections.IncludedLines(estimate).Where(line => line.HasAmount))
        {
            var list = line.Quantity * line.UnitPrice;
            var lineDiscount = line.DiscountAmount ?? (line.DiscountPercent is { } percent ? list * Math.Clamp(percent, 0m, 100m) / 100m : 0m);

            margin.Revenue += line.Net - line.DocumentDiscount;
            margin.ListPrice += list;
            margin.Discount += lineDiscount + line.DocumentDiscount;

            if (line.EstimateOptions?.UnitCost is { } unitCost)
            {
                margin.Cost += line.Quantity * unitCost;
            }
            else
            {
                margin.LinesWithoutCost++;
            }
        }

        margin.Revenue = Math.Round(margin.Revenue, 2, MidpointRounding.AwayFromZero);
        margin.Cost = Math.Round(margin.Cost, 2, MidpointRounding.AwayFromZero);
        margin.ListPrice = Math.Round(margin.ListPrice, 2, MidpointRounding.AwayFromZero);
        margin.Discount = Math.Round(margin.Discount, 2, MidpointRounding.AwayFromZero);

        return margin;
    }
}
