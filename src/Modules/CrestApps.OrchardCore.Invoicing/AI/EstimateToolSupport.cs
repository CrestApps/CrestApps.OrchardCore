using System.Text.Json;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Invoicing.AI;

/// <summary>
/// What the estimate and recurring plan AI tools share: finding an estimate by the number the customer was given or by
/// its id, and the admin pages they link to.
/// </summary>
internal static class EstimateToolSupport
{
    /// <summary>
    /// Finds an estimate by its number, such as EST-1001, or by its id.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="key">The number or the id.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The estimate, or <see langword="null"/> when none has that number or id.</returns>
    public static async Task<Estimate> FindAsync(IServiceProvider services, string key, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return null;
        }

        return await services.GetRequiredService<IEstimateStore>().FindByNumberAsync(key, cancellationToken)
            ?? await services.GetRequiredService<IEstimateManager>().FindByIdAsync(key, cancellationToken);
    }

    /// <summary>
    /// Gets the path of a record's Invoicing admin page, or <see langword="null"/> when there is no request to build it
    /// from.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="controller">The controller, such as <c>EstimatesAdmin</c>.</param>
    /// <param name="itemId">The record's id.</param>
    /// <returns>The path.</returns>
    public static string AdminPath(IServiceProvider services, string controller, string itemId)
        => string.IsNullOrEmpty(itemId)
            ? null
            : AIModuleTools.GetAdminPath(services, InvoicingConstants.Features.Area, controller, "Detail", new RouteValueDictionary { ["itemId"] = itemId });

    /// <summary>
    /// Reads the lines of an estimate or a draft invoice: a description, a quantity (1 when left out) and a unit price each.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="refused">How a refusal starts, such as "Nothing was drafted".</param>
    /// <param name="maxLines">The most lines taken from a chat.</param>
    /// <returns>The lines, or the sentence that says why they were refused.</returns>
    public static (List<(string Description, decimal Quantity, decimal UnitPrice)> Lines, string Error) ReadLines(AIFunctionArguments arguments, string refused, int maxLines)
    {
        var items = InvoicingToolArguments.ReadArray(arguments, "lines");

        if (items is null || items.Count == 0)
        {
            return (null, $"{refused}: give at least one line with a description and a unit price.");
        }

        if (items.Count > maxLines)
        {
            return (null, $"{refused}: a document takes at most {maxLines} lines from a chat.");
        }

        var lines = new List<(string, decimal, decimal)>();

        foreach (var item in items)
        {
            if (item.ValueKind != JsonValueKind.Object ||
                !item.TryGetProperty("description", out var description) || description.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(description.GetString()) ||
                !item.TryGetProperty("unitPrice", out var price) || !InvoicingToolArguments.TryGetDecimal(price, out var unitPrice))
            {
                return (null, $"{refused}: every line needs a description and a unit price.");
            }

            var quantity = 1m;

            if (item.TryGetProperty("quantity", out var quantityValue) && quantityValue.ValueKind != JsonValueKind.Null)
            {
                if (!InvoicingToolArguments.TryGetDecimal(quantityValue, out quantity) || quantity <= 0m)
                {
                    return (null, $"{refused}: the quantity of \"{description.GetString().Trim()}\" must be more than zero.");
                }
            }

            lines.Add((description.GetString().Trim(), quantity, unitPrice));
        }

        return (lines, null);
    }
}
