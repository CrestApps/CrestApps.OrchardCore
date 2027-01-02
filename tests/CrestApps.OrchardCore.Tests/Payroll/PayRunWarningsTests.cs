using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.Payroll.Core.Calculation;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Payroll;

/// <summary>
/// What a calculated run warns about: hours nobody pays, but not those a salary pays, and an employer with no account to
/// pay from.
/// </summary>
public sealed class PayRunWarningsTests
{
    [Fact]
    public async Task LeaveOfASalariedPerson_IsListedWithoutAWarning_AndPaysNothingMore()
    {
        var context = await EarnAsync(includeSalary: true, new PayInput { PayCodeId = "PTO", Hours = 8 }, new PayInput { PayCodeId = "PTO", Hours = 8 });
        var leave = Assert.Single(context.Lines, line => line.PayCodeId == "PTO");

        Assert.Empty(context.Warnings);
        Assert.Equal((PayLineType.Memo, 16m, 0m, 2), (leave.Type, leave.Hours, leave.Amount, leave.Sources.Count));
        Assert.Equal(2000m, context.Lines.Where(line => line.Type == PayLineType.Earning).Sum(line => line.Amount));

        // The hours of the statement aren't counted twice.
        Assert.Equal((80m, 64m), (SalariedHours.Find(context).Sum(part => part.Hours), SalariedHours.Find(context).Sum(part => part.Worked)));
    }

    [Theory]
    [InlineData("OT", null)]
    [InlineData("HOL", null)]
    [InlineData("REG15", null)]
    [InlineData("PRED", null)]
    [InlineData("PTO", PayrollConstants.TimeOffPayoutSourceKind)]
    public async Task HoursASalaryDoesNotPay_AreWarnedAbout(string code, string sourceKind)
    {
        var context = await EarnAsync(includeSalary: true, new PayInput { PayCodeId = code, Hours = 4, SourceKind = sourceKind });

        Assert.Contains("have no pay rate", Assert.Single(context.Warnings), StringComparison.Ordinal);
        Assert.DoesNotContain(context.Lines, line => line.PayCodeId == code);
    }

    [Fact]
    public async Task HoursOnARunWithoutSalaries_AddNoPay_WhichIsSaidUnlessAnAmountComesWithThem()
    {
        var hours = new PayInput { PayCodeId = "REG", Hours = 10 };
        var alone = await EarnAsync(includeSalary: false, hours);
        var withAmount = await EarnAsync(includeSalary: false, hours, new PayInput { PayCodeId = "BONUS", Amount = 500 });

        Assert.Contains("this run pays no salaries", Assert.Single(alone.Warnings), StringComparison.Ordinal);
        Assert.Empty(withAmount.Warnings);
    }

    [Fact]
    public async Task ATimesheetWithHoursNobodyPays_IsNotTakenByTheHoursTheSalaryPays()
    {
        PayInput Of(string timesheet, string code, decimal? rate = null) => new() { SourceKind = "Timesheet", SourceId = timesheet, PayCodeId = code, Hours = 8, Rate = rate };

        var context = await EarnAsync(includeSalary: true, Of("open", "REG"), Of("open", "OT"), Of("open", "UNPAID"), Of("whole", "REG"), Of("paid", "REG"), Of("paid", "OT", 25));
        var regular = Assert.Single(context.Lines, line => line.PayCodeId == "REG");

        Assert.Equal(24m, regular.Hours);
        Assert.Equal(["paid", "whole"], context.Lines.SelectMany(line => line.Sources).Select(source => source.SourceId).Distinct().Order(StringComparer.Ordinal));
        Assert.Single(context.Warnings);
    }

    [Theory]
    [InlineData("OT", "BONUS")]
    [InlineData("REG", "EXPENSE")]
    [InlineData("REG", "TIPS")]
    public async Task AnAmountThatDoesNotPayForTheHours_DoesNotHideThatTheyAddNoPay(string hours, string amount)
    {
        var context = await EarnAsync(includeSalary: false, new PayInput { PayCodeId = hours, Hours = 8 }, new PayInput { PayCodeId = amount, Amount = 50 });

        Assert.Contains("this run pays no salaries", Assert.Single(context.Warnings), StringComparison.Ordinal);
    }

    [Fact]
    public void AnEmployerWithNoAccountToPayFrom_IsToldOnce_BeforeTheRunIsProcessed()
    {
        using var services = new ServiceCollection()
            .AddSingleton<IPayStatementPaymentMethod>(new PaycheckPaymentMethod(null, null, new PassThroughStringLocalizer<PaycheckPaymentMethod>()))
            .BuildServiceProvider();
        var statements = new[] { "lee", "kim" }.Select(person => new PayStatement { StaffMemberId = person, Payments = [new PayStatementPayment { Method = NetPayMethod.Check, Amount = 100 }] }).ToList();

        // It is still said when one person is calculated again.
        var issue = Assert.Single(PayRunPaymentIssues.Of(services, new Employer(), statements, ["lee"], new PassThroughStringLocalizer<PaycheckPaymentMethod>()));

        Assert.Null(issue.StaffMemberId);
        Assert.False(issue.IsBlocker);
        Assert.Contains("'Funding account'", issue.Message, StringComparison.Ordinal);
        Assert.Empty(PayRunPaymentIssues.Of(services, new Employer { FundingBankAccountId = "bank" }, statements, null, new PassThroughStringLocalizer<PaycheckPaymentMethod>()));
    }

    [Fact]
    public void ASalaryPaidBefore_ForTheSameDays_IsWarnedAbout()
    {
        PayStatement Pay(string profile, string code, PayStatementStatus status = PayStatementStatus.Draft)
            => new() { ProfileId = profile, StaffMemberId = profile, Number = "17", Status = status, Lines = [new PayStatementLine { Type = PayLineType.Earning, PayCodeId = code, Amount = 2000 }] };

        var issue = Assert.Single(PayRunRepeatedSalaries.Of(
            [Pay("lee", "SAL"), Pay("kim", "REG"), Pay("ana", "SAL"), Pay("bo", "SAL")],
            [Pay("lee", "SAL", PayStatementStatus.Paid), Pay("kim", "SAL", PayStatementStatus.Paid), Pay("ana", "SAL", PayStatementStatus.Voided)],
            new HashSet<string>(StringComparer.Ordinal) { "SAL" },
            new PassThroughStringLocalizer<PaycheckPaymentMethod>()));

        Assert.Equal(("lee", false), (issue.StaffMemberId, issue.IsBlocker));
        Assert.Contains("statement 17", issue.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ARunOfContractors_PaysThePeopleItNames_OrTheContractorsOnItsSchedule()
    {
        var profiles = new[]
        {
            new EmployeePayProfile { StaffMemberId = "employee", PayScheduleId = "weekly", Status = PayProfileStatus.Active },
            new EmployeePayProfile { StaffMemberId = "contractor", PayScheduleId = "weekly", Status = PayProfileStatus.Active, WorkerType = PayWorkerType.Contractor },
            new EmployeePayProfile { StaffMemberId = "other", PayScheduleId = "monthly", Status = PayProfileStatus.Active, WorkerType = PayWorkerType.Contractor },
        };

        Assert.Equal(["contractor"], PayRunPeople.Of(new PayRun { Type = PayRunType.Contractor, PayScheduleId = "weekly" }, profiles).Select(profile => profile.StaffMemberId));
        Assert.Equal(["other"], PayRunPeople.Of(new PayRun { Type = PayRunType.Contractor, StaffMemberIds = ["other"] }, profiles).Select(profile => profile.StaffMemberId));
    }

    // Two weeks of someone paid 52,000 a year, with no hourly rate.
    private static async Task<PayCalculationContext> EarnAsync(bool includeSalary, params PayInput[] inputs)
    {
        var context = new PayCalculationContext
        {
            Profile = new EmployeePayProfile(),
            Pay = new StaffPayRates { PayBasis = StaffPayBasis.Salary, Salaries = [new StaffSalary { EffectiveFrom = new DateOnly(2020, 1, 1), AnnualAmount = 52000 }] },
            Codes = new[]
            {
                new PayCode { ItemId = "SAL", Code = "SAL", Class = PayCodeClass.Earning, Kind = PayCodeKinds.Salary },
                new PayCode { ItemId = "REG", Code = "REG", Class = PayCodeClass.Earning, Kind = PayCodeKinds.Regular },
                new PayCode { ItemId = "OT", Code = "OT", Class = PayCodeClass.Earning, Kind = PayCodeKinds.Overtime, Multiplier = 1.5m },
                new PayCode { ItemId = "PTO", Code = "PTO", Class = PayCodeClass.Earning, Kind = PayCodeKinds.PaidTimeOff },
                new PayCode { ItemId = "BONUS", Code = "BONUS", Class = PayCodeClass.Earning, Kind = PayCodeKinds.Bonus },
                new PayCode { ItemId = "HOL", Code = "HOL", Class = PayCodeClass.Earning, Kind = PayCodeKinds.Holiday, Multiplier = 1.5m },
                new PayCode { ItemId = "REG15", Code = "REG15", Class = PayCodeClass.Earning, Kind = PayCodeKinds.Regular, Multiplier = 1.5m },
                new PayCode { ItemId = "UNPAID", Code = "UNPAID", Class = PayCodeClass.Earning, Kind = PayCodeKinds.Unpaid },
                new PayCode { ItemId = "PRED", Code = "PRED", Class = PayCodeClass.Earning, Kind = PayCodeKinds.PredictabilityPay },
                new PayCode { ItemId = "TIPS", Code = "TIPS", Class = PayCodeClass.Earning, Kind = PayCodeKinds.Tips },
                new PayCode { ItemId = "EXPENSE", Code = "EXPENSE", Class = PayCodeClass.Reimbursement, Kind = PayCodeKinds.Reimbursement },
            }.ToDictionary(code => code.ItemId, StringComparer.Ordinal),
            PeriodStart = new DateOnly(2027, 5, 31),
            PeriodEnd = new DateOnly(2027, 6, 13),
            PayDate = new DateOnly(2027, 6, 18),
            IncludeSalary = includeSalary,
            Inputs = inputs,
        };

        await new EarningsPayCalculationStep(new PassThroughStringLocalizer<EarningsPayCalculationStep>()).ExecuteAsync(context, TestContext.Current.CancellationToken);

        return context;
    }
}
