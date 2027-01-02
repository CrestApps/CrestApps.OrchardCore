using System.Globalization;
using CrestApps.OrchardCore.Currencies;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Invoicing.Core.Services;

/// <summary>
/// The default <see cref="IEstimateMarginService"/>: the lines in the offer, one-time and one period of each recurring
/// line, against their unit costs, and the discounts against the list price, checked against the thresholds of
/// <see cref="EstimateApprovalSettings"/>. A line without a cost makes the margin unknown and needs approval, and the
/// margin rule checks the lowest margin the customer can reach by choosing optional lines.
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

        if (settings.MinimumMarginPercent is { } minimum)
        {
            if (margin.LinesWithoutCost > 0)
            {
                // A line without a cost makes the margin unknown, not 100%: someone must look at it.
                margin.Reasons.Add(S["{0} line(s) the customer may buy have no cost, so the margin can't be checked against the {1}% that needs no approval.", margin.LinesWithoutCost, minimum.ToString("0.##", CultureInfo.CurrentCulture)]);
            }
            else if (margin.MarginPercent is { } percent && percent < minimum)
            {
                margin.Reasons.Add(S["The margin is {0}%, below the {1}% that needs no approval.", percent.ToString("0.##", CultureInfo.CurrentCulture), minimum.ToString("0.##", CultureInfo.CurrentCulture)]);
            }
            else if (margin.LowestMarginPercent is { } lowest && lowest < minimum)
            {
                margin.Reasons.Add(S["With the optional lines the customer may choose, the margin can fall to {0}%, below the {1}% that needs no approval.", lowest.ToString("0.##", CultureInfo.CurrentCulture), minimum.ToString("0.##", CultureInfo.CurrentCulture)]);
            }
        }

        if (settings.MaximumDiscountPercent is { } maximum && margin.DiscountPercent > maximum)
        {
            margin.Reasons.Add(S["The discount is {0}%, above the {1}% that needs no approval.", margin.DiscountPercent.ToString("0.##", CultureInfo.CurrentCulture), maximum.ToString("0.##", CultureInfo.CurrentCulture)]);
        }

        return margin;
    }

    /// <summary>
    /// Works out the margin and the discount of a calculated estimate, without the thresholds: the lines in the offer,
    /// and the lowest margin the customer can reach by choosing optional lines or sections later.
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

        // What the customer may still add: each optional section not chosen, with its lines, and each optional line not
        // chosen. A line of a section left out counts on its own too, which can only make the worst case lower.
        var revenue = margin.Revenue;
        var cost = margin.Cost;
        var choices = new List<(decimal Revenue, decimal Cost)>();

        foreach (var section in EstimateSections.Of(estimate))
        {
            if (!section.IsIncluded)
            {
                choices.Add(Choice(section.Lines.Where(line => line.HasAmount && EstimateSections.IsLineChosen(line)), margin));
            }

            foreach (var line in section.Lines.Where(line => line.HasAmount && !EstimateSections.IsLineChosen(line)))
            {
                choices.Add(Choice([line], margin));
            }
        }

        margin.LowestMarginPercent = LowestMargin(revenue, cost, choices);

        var currency = estimate.Currency;
        margin.Revenue = CurrencyScale.Round(margin.Revenue, currency);
        margin.Cost = CurrencyScale.Round(margin.Cost, currency);
        margin.ListPrice = CurrencyScale.Round(margin.ListPrice, currency);
        margin.Discount = CurrencyScale.Round(margin.Discount, currency);

        return margin;
    }

    private static (decimal Revenue, decimal Cost) Choice(IEnumerable<DocumentLine> lines, EstimateMargin margin)
    {
        var revenue = 0m;
        var cost = 0m;

        foreach (var line in lines)
        {
            revenue += line.Net - line.DocumentDiscount;

            if (line.EstimateOptions?.UnitCost is { } unitCost)
            {
                cost += line.Quantity * unitCost;
            }
            else
            {
                margin.LinesWithoutCost++;
            }
        }

        return (revenue, cost);
    }

    // Adds, one at a time, the choice that lowers the margin most, until no choice lowers it.
    private static decimal? LowestMargin(decimal revenue, decimal cost, List<(decimal Revenue, decimal Cost)> choices)
    {
        var lowest = Percent(revenue, cost);
        var left = choices.Where(choice => choice.Revenue != 0m || choice.Cost != 0m).ToList();

        while (left.Count > 0)
        {
            var best = -1;
            decimal? bestPercent = null;

            for (var i = 0; i < left.Count; i++)
            {
                var percent = Percent(revenue + left[i].Revenue, cost + left[i].Cost);

                if (percent is { } value && (bestPercent is null || value < bestPercent))
                {
                    best = i;
                    bestPercent = value;
                }
            }

            if (best < 0 || (lowest is { } current && bestPercent >= current))
            {
                break;
            }

            revenue += left[best].Revenue;
            cost += left[best].Cost;
            lowest = bestPercent;
            left.RemoveAt(best);
        }

        return lowest;
    }

    private static decimal? Percent(decimal revenue, decimal cost)
        => revenue == 0m ? null : Math.Round((revenue - cost) / revenue * 100m, 2, MidpointRounding.AwayFromZero);
}
