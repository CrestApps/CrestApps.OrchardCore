using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Inventory.Core.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.ReferenceCompany.Tests;

/// <summary>
/// Whether the store's own services say what the answers say.
/// </summary>
public sealed class SalesLayerTests : IClassFixture<SalesLayerSite>
{
    private readonly SalesLayerSite _site;

    public SalesLayerTests(SalesLayerSite site)
    {
        _site = site;
    }

    [Fact]
    public Task Site_HasTheStateEverySetUpHas()
        => ExpectedState.AssertAsync(_site, ReferenceLayers.Sales);

    [Fact]
    public async Task Orders_HaveTheAmountsOfTheAnswers()
    {
        var state = await ReadStateAsync();
        var answers = new ReferenceAnswers(_site.Tables).Sales;

        Assert.Equal(180, state["orders"].Count);
        Assert.Empty(Compare(state, answers));
    }

    [Fact]
    public async Task OneCentInATable_MakesTheComparisonFail()
    {
        var state = await ReadStateAsync();
        var changed = _site.Tables.With("order-refunds", "f01", "amount", "25.01");

        var difference = Assert.Single(Compare(state, new ReferenceAnswers(changed).Sales));
        Assert.Contains(_site.Tables.Find("order-refunds", "f01")["order"], difference, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Stock_EqualsTheAnswers_AndTheLowStockFilterListsTheSameProducts()
    {
        var state = await ReadStateAsync();
        var answers = new ReferenceAnswers(_site.Tables).Sales;

        foreach (var (key, answer) in answers.Stock)
        {
            var record = state["stock"][ReferenceId.For("product", key)];

            Assert.Equal((key, answer.OnHand, answer.Held), (key, Number(record, "OnHand"), Number(record, "Reserved")));
        }

        var low = await _site.InTenantAsync(async services =>
        {
            var (_, items) = await services.GetRequiredService<IStockItemStore>().PageAsync(new StockItemQuery { Filter = StockItemFilter.Low }, 0, 100);

            return items.Select(item => item.ContentItemId).Order(StringComparer.Ordinal).ToList();
        });

        Assert.Equal(answers.Stock.Values.Where(stock => stock.IsLow).Select(stock => ReferenceId.For("product", stock.Product)).Order(StringComparer.Ordinal), low);
    }

    [Fact]
    public void Reorder_LeavesOutWhatIsDiscontinuedOrOnItsWay_AndOrdersFullPacks()
    {
        var reorder = new ReferenceAnswers(_site.Tables).Sales.Reorder.ToDictionary(line => line.Product, line => line.Quantity);

        Assert.DoesNotContain("step-stool", reorder.Keys);
        Assert.DoesNotContain("copy-paper-case", reorder.Keys);
        Assert.DoesNotContain("safety-glasses", reorder.Keys);

        // 72 wanted, 15 there: 57, in packs of 24.
        Assert.Equal(72, reorder["pen-box"]);

        // 90 wanted, 28 there, 48 late but coming: 14, and the supplier sells at least 48.
        Assert.Equal(48, reorder["work-gloves"]);

        // The purchase order is a draft, so nothing is on its way.
        Assert.Equal(60, reorder["plywood-half"]);
    }

    [Fact]
    public async Task GiftCards_HaveTheBalancesOfTheAnswers()
    {
        var state = await ReadStateAsync();

        foreach (var (key, balance) in new ReferenceAnswers(_site.Tables).Sales.GiftCardBalances)
        {
            Assert.Equal((key, balance), (key, Number(state["giftCards"][ReferenceId.For("gift-card", key)], "Balance")));
        }
    }

    private Task<CompanyState> ReadStateAsync()
        => ReferenceCompany.ReadStateAsync(_site.Host, ReferenceCompanySite.Tenant, ReferenceLayers.Sales);

    private static List<string> Compare(CompanyState state, SalesAnswers answers)
    {
        var differences = new List<string>();

        foreach (var order in answers.Orders.Values)
        {
            var record = state["orders"][ReferenceId.For("order", order.Key)];

            Check(order.Key, "subtotal", order.Subtotal, Number(record, "Subtotal"));
            Check(order.Key, "refundable", order.Refundable, Number(record, "Refundable"));
            Check(order.Key, "refunded", order.Refunded, Number(record, "RefundedAmount"));

            if (order.IsPaid)
            {
                Check(order.Key, "discount", order.Discount, Number(record, "Discount"));
                Check(order.Key, "total", order.Total, Number(record, "Total"));
                Check(order.Key, "gift card", order.PaidByGiftCard, Number(record, "Tendered"));
            }
        }

        return [.. differences.GroupBy(line => line.Split(' ')[0]).Select(group => string.Join("; ", group))];

        void Check(string key, string what, decimal expected, decimal actual)
        {
            if (expected != actual)
            {
                differences.Add($"{key} {what}: {expected} expected, {actual} found");
            }
        }
    }

    // A record leaves empty values out, and zero is not empty.
    private static decimal Number(JsonObject record, string name)
        => record[name]?.GetValue<decimal>() ?? 0m;
}
