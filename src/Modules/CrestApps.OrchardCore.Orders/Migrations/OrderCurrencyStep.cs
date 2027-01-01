using System.Globalization;
using CrestApps.OrchardCore.Orders.Core;
using CrestApps.OrchardCore.Orders.Core.Indexes;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Orders.Services;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.Logging;
using YesSql;

namespace CrestApps.OrchardCore.Orders.Migrations;

/// <summary>
/// Gives the orders stored without a currency the one on record (<see cref="OrderCurrencyService"/>). An order made by staff,
/// at a register or by an agent was stored without one, so its amounts were shown with a generic currency sign and its checkout
/// billed it in the store's currency. An order for which nothing on record tells the currency is left as it is.
/// </summary>
/// <remarks>
/// It runs in the background, some pages of orders a minute from where the last run got to, until none is left. An order that
/// has a currency is never changed, so running it again changes nothing.
/// </remarks>
internal sealed class OrderCurrencyStep : IResumableStep
{
    /// <summary>
    /// The step's name.
    /// </summary>
    internal const string StepName = "Orders.Currency";

    private const int PagesPerRun = 50;

    private readonly ISession _session;
    private readonly IOrderStore _orders;
    private readonly OrderCurrencyService _currencies;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="OrderCurrencyStep"/> class.
    /// </summary>
    /// <param name="session">The YesSql session.</param>
    /// <param name="orders">The orders. The store never saves one over a copy saved since it was read.</param>
    /// <param name="currencies">Finds the currency on record for an order.</param>
    /// <param name="logger">The logger.</param>
    public OrderCurrencyStep(
        ISession session,
        IOrderStore orders,
        OrderCurrencyService currencies,
        ILogger<OrderCurrencyStep> logger)
    {
        _session = session;
        _orders = orders;
        _currencies = currencies;
        _logger = logger;
    }

    /// <inheritdoc/>
    public string Name => StepName;

    /// <summary>
    /// Gets or sets how many orders are read, and committed, at a time.
    /// </summary>
    internal int PageSize { get; set; } = 100;

    /// <inheritdoc/>
    public async Task<bool> RunAsync(ResumableStepContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var after = long.TryParse(context.Cursor, NumberStyles.Integer, CultureInfo.InvariantCulture, out var cursor) ? cursor : 0;
        var changed = 0;
        var done = false;

        for (var page = 0; page < PagesPerRun && !done && !cancellationToken.IsCancellationRequested; page++)
        {
            // Paged by the id of the index row, which only grows: an order saved meanwhile gets a new row at the end, where it
            // is read again, so none is passed over.
            var rows = (await _session.QueryIndex<OrderIndex>(index => index.Id > after, OrderConstants.CollectionName)
                .OrderBy(index => index.Id)
                .Take(PageSize)
                .ListAsync(cancellationToken)).ToArray();

            if (rows.Length > 0)
            {
                changed += await UpdateAsync(rows.Select(row => row.ItemId).ToArray(), cancellationToken);
                after = rows[^1].Id;
            }

            done = rows.Length < PageSize;
        }

        context.Cursor = after.ToString(CultureInfo.InvariantCulture);

        if (changed > 0 && _logger.IsEnabled(LogLevel.Information))
        {
            _logger.LogInformation("{Count} orders stored without a currency were given theirs.", changed);
        }

        return done;
    }

    private async Task<int> UpdateAsync(string[] orderIds, CancellationToken cancellationToken)
    {
        var changed = 0;
        var unknown = new List<Order>();

        foreach (var order in (await _orders.GetAsync(orderIds, cancellationToken)).Where(order => string.IsNullOrEmpty(order.Currency)))
        {
            if (await _currencies.TryFillAsync(order, cancellationToken))
            {
                // An order saved since it was read, such as by its payment, isn't put back: the run fails, nothing of the page
                // is saved, and the next run reads it again.
                await _orders.UpdateAsync(order, cancellationToken);
                changed++;
            }
            else
            {
                unknown.Add(order);
            }
        }

        await _session.SaveChangesAsync(cancellationToken);

        // Each is listed, and committed, by itself.
        foreach (var order in unknown)
        {
            await _currencies.ListWaitedForAsync(order, cancellationToken);
        }

        return changed;
    }
}
