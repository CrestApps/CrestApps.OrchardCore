using System.Globalization;
using CrestApps.OrchardCore.Orders.Core;
using CrestApps.OrchardCore.Orders.Core.Indexes;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using YesSql;

namespace CrestApps.OrchardCore.Orders.Migrations;

/// <summary>
/// Gives the returns stored without a currency their order's, once <see cref="OrderCurrencyStep"/> gave the orders theirs.
/// It's a step of the Returns feature, so returns get theirs too when that feature is turned on after the update.
/// </summary>
internal sealed class OrderReturnCurrencyStep : IResumableStep
{
    /// <summary>
    /// The step's name.
    /// </summary>
    internal const string StepName = "Orders.ReturnCurrency";

    private readonly ISession _session;
    private readonly IOrderReturnStore _returns;
    private readonly IOrderStore _orders;
    private readonly ResumableSteps _steps;

    /// <summary>
    /// Initializes a new instance of the <see cref="OrderReturnCurrencyStep"/> class.
    /// </summary>
    /// <param name="session">The YesSql session.</param>
    /// <param name="returns">The returns. The store never saves one over a copy saved since it was read.</param>
    /// <param name="orders">The orders, whose currency their returns are in.</param>
    /// <param name="steps">The pending steps, to wait for the orders' own.</param>
    public OrderReturnCurrencyStep(
        ISession session,
        IOrderReturnStore returns,
        IOrderStore orders,
        ResumableSteps steps)
    {
        _session = session;
        _returns = returns;
        _orders = orders;
        _steps = steps;
    }

    /// <inheritdoc/>
    public string Name => StepName;

    /// <summary>
    /// Gets or sets how many returns are read at a time.
    /// </summary>
    internal int PageSize { get; set; } = 500;

    /// <inheritdoc/>
    public async Task<bool> RunAsync(ResumableStepContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (await _steps.IsPendingAsync(OrderCurrencyStep.StepName))
        {
            return false;
        }

        var after = long.TryParse(context.Cursor, NumberStyles.Integer, CultureInfo.InvariantCulture, out var cursor) ? cursor : 0;

        // Paged by the id of the index row, as the orders are.
        var rows = (await _session.QueryIndex<OrderReturnIndex>(index => index.Id > after, OrderConstants.CollectionName)
            .OrderBy(index => index.Id)
            .Take(PageSize)
            .ListAsync(cancellationToken)).ToArray();

        foreach (var row in rows)
        {
            if (await _returns.FindByIdAsync(row.ItemId, cancellationToken) is { Currency: null or "" } orderReturn &&
                await _orders.FindByIdAsync(orderReturn.OrderId, cancellationToken) is { Currency.Length: > 0 } order)
            {
                orderReturn.Currency = order.Currency;

                await _returns.UpdateAsync(orderReturn, cancellationToken);
            }
        }

        await _session.SaveChangesAsync(cancellationToken);

        context.Cursor = (rows.Length > 0 ? rows[^1].Id : after).ToString(CultureInfo.InvariantCulture);

        return rows.Length < PageSize;
    }
}
