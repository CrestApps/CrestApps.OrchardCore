namespace CrestApps.OrchardCore.ReferenceCompany.Tests;

/// <summary>
/// What the calculator says about the people a pay run is most likely to get wrong, worked out by hand.
/// </summary>
public sealed class PeopleAnswersTests
{
    private readonly PeopleAnswers _answers = new ReferenceAnswers(ReferenceTables.Load()).People;

    [Theory]
    [InlineData("marcus-webb", PayBlock.BankAccountNotVerified)]
    [InlineData("priya-nair", PayBlock.ProfileNotFinished)]
    [InlineData("helen-ortiz", PayBlock.OnLeave)]
    [InlineData("tobias-weber", PayBlock.TimesheetNotSubmitted)]
    [InlineData("ethan-brooks", PayBlock.TimesheetNotApproved)]
    [InlineData("nina-kowalski", PayBlock.TimesheetRejected)]
    public void PersonWhoCannotBePaidYet_HasTheirReason(string staff, PayBlock reason)
        => Assert.Equal([reason], _answers.Current[staff].Blocks);

    [Fact]
    public void EveryoneElse_CanBePaid()
        => Assert.Equal(6, _answers.Current.Values.Count(answer => answer.Blocks.Count > 0));

    // Derek worked 11 hours on one day, after the meal. Yusuf worked 10 on one day and 4 on a Saturday.
    [Theory]
    [InlineData("derek-sullivan", "OT", 3)]
    [InlineData("yusuf-demir", "OT", 6)]
    [InlineData("andre-silva", "HOL", 4)]
    [InlineData("andre-silva", "HPAY", 8)]
    [InlineData("carla-mendes", "SICK", 8)]
    [InlineData("bella-tran", "PTO", 24)]
    public void HoursOfTheOpenPeriod_AreTheOnesWorkedOutByHand(string staff, string code, double hours)
        => Assert.Equal((decimal)hours, _answers.Current[staff].Lines.Where(line => line.Code == code).Sum(line => line.Hours));

    [Fact]
    public void RaiseInTheMiddleOfAPeriod_PaysTwoRates()
        => Assert.Equal([21.60m, 22.40m], _answers.Current["carla-mendes"].Lines.Where(line => line.Code == "REG").Select(line => line.Rate.Value).Order());

    [Fact]
    public void SheetHandedInLate_IsTheOnlyOneLockedAndNotPaid()
    {
        var sheet = Assert.Single(_answers.UnpaidTimesheets);

        Assert.Equal(("leo-fischer", new DateOnly(2026, 11, 8), "Locked"), (sheet.Staff, sheet.PeriodStart, sheet.Status));
    }

    [Fact]
    public void LoanThatIsPaidBack_IsTakenSixTimes()
    {
        Assert.Equal(6, _answers.Runs.Values.Count(run => run["kira-johansson"].Deductions.ContainsKey("LOAN")));
        Assert.False(_answers.Current["kira-johansson"].Deductions.ContainsKey("LOAN"));
    }

    [Fact]
    public void OrderOfACreditor_StartsWithThePayOfDecember()
    {
        Assert.DoesNotContain(_answers.Runs.Values, run => run["yusuf-demir"].Deductions.ContainsKey("GARN"));
        Assert.Equal(95m, _answers.Current["yusuf-demir"].Deductions["GARN"]);
    }
}
