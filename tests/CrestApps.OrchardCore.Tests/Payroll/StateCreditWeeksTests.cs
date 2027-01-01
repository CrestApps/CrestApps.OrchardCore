using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates.WageFiles;
using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.Tests.Payroll;

/// <summary>
/// The weeks Pennsylvania credits an employee with: Form UC-2A, item 8, counts the calendar weeks of the quarter in which
/// someone earned the amount of the form's recipe.
/// </summary>
public sealed class StateCreditWeeksTests
{
    private const string Tax = "US-PA-SUI";

    private static readonly DateOnly _from = new(2026, 7, 1);
    private static readonly DateOnly _to = new(2026, 9, 30);
    private static readonly decimal _wages = PayrollTaxFormRecipes.Form("payroll-tax-forms-us-pa.recipe.json", "US-PA-UC2").Values.Single(value => value.Name == "CreditWeekWages").Amount;

    [Fact]
    public void AWholeQuarter_HasEveryWeekThatEndsInIt()
        // Saturdays July 4 to September 26, paid every two weeks from June 28.
        => Assert.Equal(13, Count([.. Enumerable.Range(0, 7).Select(index => Pay(new DateOnly(2026, 6, 28).AddDays(14 * index), 14, 1000))]));

    [Theory]
    [InlineData(116, 1)]
    [InlineData(115.99, 0)]
    public void AWeek_CountsFromTheAmount(decimal earned, int weeks)
        => Assert.Equal(weeks, Count([Pay(new DateOnly(2026, 7, 12), 7, earned)]));

    [Fact]
    public void AWeekEarnedInTheQuarter_CountsWhenItIsPaidLater_AndOneOfAnotherQuarterDoesNot()
        => Assert.Equal(1, Count([Pay(new DateOnly(2026, 9, 20), 7, 500, new DateOnly(2026, 10, 9)), Pay(new DateOnly(2026, 6, 21), 7, 500, new DateOnly(2026, 7, 3))]));

    [Fact]
    public void AVoidedStatement_DoesNotCount()
    {
        var paid = Pay(new DateOnly(2026, 7, 12), 7, 500);
        var reversal = Pay(new DateOnly(2026, 7, 12), 7, -500);

        paid.ItemId = "paid";
        reversal.VoidOf = "paid";

        Assert.Equal(0, Count([paid, reversal]));
    }

    [Theory]
    [InlineData("43-3031", true)]
    [InlineData("433031", false)]
    [InlineData("43-303a", false)]
    [InlineData(null, false)]
    public void AnOccupationCode_HasItsShape(string code, bool isCode)
        => Assert.Equal(isCode, OccupationCodes.IsCode(code));

    private static int Count(PayStatement[] statements)
        => StateCreditWeeks.Count(statements, Tax, _wages, _from, _to);

    private static PayStatement Pay(DateOnly start, int days, decimal wages, DateOnly? payDate = null)
        => new()
        {
            ItemId = $"{start:yyyyMMdd}{wages}",
            PeriodStart = start,
            PeriodEnd = start.AddDays(days - 1),
            PayDate = payDate ?? start.AddDays(days + 5),
            Lines = [new PayStatementLine { Type = PayLineType.Tax, TaxCode = Tax, Jurisdiction = "US-PA", TaxableWages = wages, SubjectWages = wages }],
        };
}
