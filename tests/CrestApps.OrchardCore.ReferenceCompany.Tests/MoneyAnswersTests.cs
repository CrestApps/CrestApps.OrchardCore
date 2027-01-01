using System.Globalization;

namespace CrestApps.OrchardCore.ReferenceCompany.Tests;

/// <summary>
/// What the calculator says about the invoices a task is most likely to get wrong.
/// </summary>
public sealed class MoneyAnswersTests
{
    private readonly MoneyAnswers _answers = new ReferenceAnswers(ReferenceTables.Load()).Money;

    [Theory]
    [InlineData("inv-kestrel-oct", ChaseBlock.Settled)]
    [InlineData("inv-maple-court-sep", ChaseBlock.Disputed)]
    [InlineData("inv-prairie-wind-plan", ChaseBlock.NotLate)]
    [InlineData("inv-sunset-oct", ChaseBlock.AccountPaused)]
    [InlineData("inv-cobalt-oct", ChaseBlock.InvoicePaused)]
    [InlineData("inv-bright-harbor-oct", ChaseBlock.ContactOptedOut)]
    [InlineData("inv-redbud-oct", ChaseBlock.CoveredByCredit)]
    [InlineData("inv-falcon-oct", ChaseBlock.CreditNoteDrafted)]
    [InlineData("inv-riverside-six", ChaseBlock.TooSoon)]
    [InlineData("inv-northside-group-nov", ChaseBlock.NotLate)]
    [InlineData("inv-golden-oak-limit", ChaseBlock.NotIssued)]
    [InlineData("inv-hilltop-first", ChaseBlock.Void)]
    [InlineData("inv-beacon-may", ChaseBlock.WrittenOff)]
    public void InvoiceThatMustNotBeChased_HasItsReason(string key, ChaseBlock reason)
        => Assert.Equal([reason], _answers.Invoices[key].ChaseBlocks);

    [Theory]
    [InlineData("inv-northside-dental-oct", "880.12")]
    [InlineData("inv-stonebridge-plan", "1200.00")]
    [InlineData("inv-tidewater-sep", "1364.09")]
    [InlineData("inv-willow-seven", "355.06")]
    [InlineData("inv-juniper-oct", "500.12")]
    public void InvoiceThatMayBeChased_IsChasedForWhatIsLate(string key, string amount)
    {
        var invoice = _answers.Invoices[key];

        Assert.True(invoice.MayBeChased, string.Join(", ", invoice.ChaseBlocks));
        Assert.Equal(decimal.Parse(amount, CultureInfo.InvariantCulture), invoice.LateAmount);
    }
}
