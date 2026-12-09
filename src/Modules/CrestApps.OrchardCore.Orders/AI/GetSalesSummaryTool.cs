using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Orders.Dashboard;
using CrestApps.OrchardCore.Orders.Reports;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Orders.AI;

/// <summary>
/// Sums the orders paid in a period, as the Sales report of Reports › Commerce does: the orders
/// <see cref="OrderReportReader.ReadPaidAsync"/> reads, summed per currency by <see cref="OrderReportAggregator"/>, so
/// amounts in two currencies are never added. The days are read and written in the site's (or the caller's) time zone
/// through <see cref="ILocalClock"/>, and a channel narrows the orders as the dashboard's sales widget does.
/// </summary>
internal sealed class GetSalesSummaryTool : OrdersAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "getSalesSummary";

    /// <summary>
    /// The longest period the tool sums, in days: every order of the period is read.
    /// </summary>
    public const int MaxDays = 1096;

    // The days the period covers when it is not given: the last 30, today included.
    private const int DefaultDays = 30;

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "from": {
          "type": "string",
          "description": "The first day of the period, yyyy-MM-dd, in the site's time zone. The 30 days ending today when from and to are left out."
        },
        "to": {
          "type": "string",
          "description": "The last day of the period, yyyy-MM-dd, in the site's time zone; today when left out."
        },
        "channel": {
          "type": "string",
          "enum": ["online", "pos", "draft", "agent"],
          "description": "Only the orders made online, at the point of sale (pos), by staff (draft) or by AI agents (agent). Every channel when left out."
        },
        "breakdown": {
          "type": "string",
          "enum": ["none", "day", "month"],
          "description": "none (the default) gives the totals only; day or month also gives the totals of each day or month the orders were paid on."
        }
      },
      "required": [],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Sums the orders paid in a period, in each currency: orders, items sold, gross sales, discounts, shipping, tax, total charged, refunded, net, average order value and items per order, optionally by day or month and for one channel. Days are in the site's time zone; amounts in different currencies are never added together.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var channel = ReadString(arguments, "channel")?.ToLowerInvariant();

        if (channel is not (null or OrderChannels.Online or OrderChannels.PointOfSale or OrderChannels.Draft or OrderChannels.Agent))
        {
            return "Nothing was summed: channel must be online, pos, draft or agent.";
        }

        var breakdown = ReadString(arguments, "breakdown")?.ToLowerInvariant() ?? "none";

        if (breakdown is not ("none" or "day" or "month"))
        {
            return "Nothing was summed: breakdown must be none, day or month.";
        }

        var localClock = services.GetRequiredService<ILocalClock>();
        var utcNow = DateTime.SpecifyKind(services.GetRequiredService<IClock>().UtcNow, DateTimeKind.Utc);
        var today = (await localClock.ConvertToLocalAsync(new DateTimeOffset(utcNow))).DateTime.Date;

        if (!TryReadDay(arguments, "from", out var fromDay) || !TryReadDay(arguments, "to", out var toDay))
        {
            return "Nothing was summed: write from and to as yyyy-MM-dd.";
        }

        var lastDay = toDay ?? today;
        var firstDay = fromDay ?? lastDay.AddDays(1 - DefaultDays);

        if (lastDay < firstDay)
        {
            return "Nothing was summed: from must be on or before to.";
        }

        if ((lastDay - firstDay).TotalDays >= MaxDays)
        {
            return $"Nothing was summed: a period is at most {MaxDays} days (three years). Ask for a shorter one.";
        }

        var fromUtc = await localClock.ToUtcLenientAsync(firstDay);
        var toUtc = await localClock.ToUtcLenientAsync(lastDay.AddDays(1));
        var orders = new List<Order>();

        await foreach (var order in services.GetRequiredService<OrderReportReader>().ReadPaidAsync(fromUtc, toUtc, cancellationToken))
        {
            if (SalesSummaryPartDisplayDriver.InChannel(order, channel))
            {
                orders.Add(order);
            }
        }

        var timeZone = await GetTimeZoneAsync(localClock);
        var byMonth = breakdown == "month";
        var format = byMonth ? "yyyy-MM" : "yyyy-MM-dd";

        var currencies = OrderReportAggregator.Summarize(orders)
            .Select(totals => new
            {
                currency = totals.Currency,
                orders = totals.Orders,
                itemsSold = totals.Units,
                grossSales = totals.Gross,
                discounts = totals.Discounts,
                shipping = totals.Shipping,
                tax = totals.Tax,
                totalCharged = totals.Total,
                refunded = totals.Refunded,
                net = totals.Net,
                averageOrderValue = totals.AverageOrderValue,
                itemsPerOrder = totals.ItemsPerOrder,
                periods = breakdown == "none"
                    ? null
                    : OrderReportAggregator.Bucket(orders.Where(order => string.Equals(order.Currency ?? string.Empty, totals.Currency, StringComparison.OrdinalIgnoreCase)), timeZone, byMonth)
                        .Select(bucket => new
                        {
                            period = bucket.Start.ToString(format, CultureInfo.InvariantCulture),
                            orders = bucket.Totals.Orders,
                            totalCharged = bucket.Totals.Total,
                            refunded = bucket.Totals.Refunded,
                            net = bucket.Totals.Net,
                        })
                        .ToArray(),
            })
            .ToArray();

        return Json(new
        {
            from = firstDay.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            to = lastDay.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            channel = channel ?? "all",
            currencies,
            message = currencies.Length == 0
                ? "No orders were paid in this period."
                : "Orders paid in the period, canceled ones included, each in its own currency: amounts in different currencies are never added together. Refunded is what was given back for these orders, whenever it was; net is total charged less refunded.",
        });
    }

    // A day as yyyy-MM-dd; true with null when it isn't given.
    private static bool TryReadDay(AIFunctionArguments arguments, string name, out DateTime? day)
    {
        day = null;

        if (ReadString(arguments, name) is not { } text)
        {
            return true;
        }

        if (!DateTime.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
        {
            return false;
        }

        day = parsed;

        return true;
    }

    private static async Task<TimeZoneInfo> GetTimeZoneAsync(ILocalClock localClock)
    {
        var timeZoneId = (await localClock.GetLocalTimeZoneAsync())?.TimeZoneId;

        return !string.IsNullOrEmpty(timeZoneId) && TimeZoneInfo.TryFindSystemTimeZoneById(timeZoneId, out var timeZone)
            ? timeZone
            : TimeZoneInfo.Utc;
    }
}
