namespace CrestApps.OrchardCore.ReferenceCompany.Tests;

/// <summary>
/// The rules of the calculator that no row of the default pack needs, checked on a changed cell.
/// </summary>
public sealed class SalesAnswersTests
{
    private readonly ReferenceTables _tables = ReferenceTables.Load();

    [Fact]
    public void Refund_OfEverything_PutsTheGiftCardsPartBackOnTheCard()
    {
        var order = new ReferenceAnswers(_tables).Sales.Orders["o10091"];
        var sales = new ReferenceAnswers(_tables.With("order-refunds", "f08", "amount", "all")).Sales;

        Assert.True(order.PaidByGiftCard > 0m);
        Assert.Equal(order.Total, sales.Orders["o10091"].Refunded);
        Assert.Equal(new ReferenceAnswers(_tables).Sales.GiftCardBalances["gc-birthday"] + order.PaidByGiftCard, sales.GiftCardBalances["gc-birthday"]);
    }

    [Fact]
    public void Exchange_ThatIsCompleted_RefundsNothing()
    {
        var sales = new ReferenceAnswers(_tables.With("order-returns", "r01", "resolution", "Exchange")).Sales;

        Assert.Equal(0m, sales.Orders[_tables.Find("order-returns", "r01")["order"]].Refunded);
    }

    [Fact]
    public void Refunds_ThatAddUpToAll_PutTheGoodsBack()
    {
        // The order had two partial refunds; the second now takes the rest and restocks.
        var partial = new ReferenceAnswers(_tables).Sales;
        var all = new ReferenceAnswers(_tables.With("order-refunds", "f05", "amount", "all").With("order-refunds", "f05", "restock", "yes")).Sales;
        var goods = _tables["order-lines"].Where(line => line["order"] == "o10092" && partial.Stock.ContainsKey(line["product"])).ToList();

        Assert.NotEmpty(goods);
        Assert.All(goods.GroupBy(line => line["product"]), lines => Assert.Equal(
            partial.Stock[lines.Key].OnHand + lines.Sum(line => line.Integer("quantity")),
            all.Stock[lines.Key].OnHand));
    }

    [Fact]
    public void ReturnValue_OfAnOrderWithACoupon_IsWhatTheBuyerPaid()
    {
        // Two of four chairs at 164.00, from an order of 814.00 that had 20.00 off.
        Assert.Equal(319.94m, new ReferenceAnswers(_tables).Sales.ReturnValues["r09"]);
    }

    [Fact]
    public void RefundOfAReturn_IsWhatTheBuyerPaid()
    {
        var values = new ReferenceAnswers(_tables).Sales.ReturnValues;
        var refunded = _tables["order-returns"].Where(row => row["refunded"] is not null).ToList();

        // The staff gave back what the table says, which the calculator never reads.
        Assert.Equal(["r01", "r03", "r05"], refunded.Select(row => row.Key));
        Assert.All(refunded, row => Assert.Equal(values[row.Key], row.Number("refunded")));
    }

    [Fact]
    public void Reorder_WithoutAPackSize_OrdersSingleUnits()
    {
        var sales = new ReferenceAnswers(_tables.With("products", "pen-box", "supplierPack", string.Empty)).Sales;

        // 72 wanted, 15 there.
        Assert.Equal(57, sales.Reorder.Single(line => line.Product == "pen-box").Quantity);
    }

    [Fact]
    public void Moment_BeforeTheTablesEnd_IsRefused()
        => Assert.Throws<ArgumentOutOfRangeException>(() => new ReferenceAnswers(_tables, ReferenceCompanyOptions.DefaultMoment.AddMinutes(-1)));
}
