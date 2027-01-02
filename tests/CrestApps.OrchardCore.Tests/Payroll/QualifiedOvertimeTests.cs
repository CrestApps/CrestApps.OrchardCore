using CrestApps.Core;
using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.Payroll.Core.Calculation;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;

namespace CrestApps.OrchardCore.Tests.Payroll;

/// <summary>
/// The overtime premium federal law requires, W-2 box 12 code TT: half the regular rate of the hours over 40 in a week.
/// </summary>
public sealed class QualifiedOvertimeTests
{
    private static readonly PayCode _regular = Code("reg", PayCodeKinds.Regular);
    private static readonly PayCode _overtime = Code("ot", PayCodeKinds.Overtime, 1.5m);
    private static readonly PayCode _doubleTime = Code("dt", PayCodeKinds.DoubleTime, 2m);
    private static readonly PayCode _bonus = Code("bonus", PayCodeKinds.Bonus);
    private static readonly Dictionary<string, PayCode> _codes = new[] { _regular, _overtime, _doubleTime, _bonus }.ToDictionary(code => code.ItemId, StringComparer.Ordinal);

    // The figures of the shipped federal rule, never a copy of them.
    private static readonly QualifiedOvertimeRule _rule = QualifiedOvertime.RuleOn(CrestApps.OrchardCore.Tests.Taxation.ShippedTaxRules.Read("united-states-2026").Rules, new DateOnly(2026, 11, 20));

    private static readonly DateOnly _sunday = new(2026, 11, 1);

    [Fact]
    public async Task TenHoursOverForty_AtTimeAndAHalf_QualifyHalfTheRate()
    {
        // 50 hours at 20.00, 10 of them at 1.5: 300.00 of overtime pay, of which 10 x 10.00 is the premium.
        var context = await CalculateAsync([Hours("reg", 40, 1), Hours("ot", 10, 5)]);

        Assert.Equal(100m, Total(context));
        Assert.Equal(100m, context.Lines.Single(line => line.PayCodeId == "ot" && line.Hours is not null).QualifiedOvertime);
        Assert.Null(context.Lines.Single(line => line.PayCodeId == "reg").QualifiedOvertime);
    }

    [Fact]
    public async Task ABonusThatRaisesTheRegularRate_RaisesWhatQualifies()
    {
        // The 100.00 bonus makes the week 1,100.00 for 50 hours: 22.00 an hour, half of it on 10 hours is 110.00.
        var context = await CalculateAsync([Hours("reg", 40, 1), Hours("ot", 10, 5), new PayInput { PayCodeId = "bonus", Amount = 100, Date = _sunday.AddDays(5) }]);

        Assert.Equal(110m, Total(context));
        Assert.Equal([100m, 10m], context.Lines.Where(line => line.PayCodeId == "ot").Select(line => line.QualifiedOvertime.Value));
    }

    [Fact]
    public async Task DoubleTimeAContractAsksForInAWeekUnderForty_DoesntQualify()
    {
        // 38 hours, 6 of them over 8 a day and paid double by contract: no hour is over 40.
        var context = await CalculateAsync([Hours("reg", 32, 1), Hours("dt", 6, 2)]);

        Assert.Equal(0m, Total(context));
        Assert.All(context.Lines.Where(line => line.PayCodeId == "dt"), line => Assert.Equal(0m, line.QualifiedOvertime));
    }

    [Fact]
    public async Task DoubleTimeOverForty_QualifiesOnlyTheHalf()
    {
        var context = await CalculateAsync([Hours("reg", 40, 1), Hours("dt", 10, 5)]);

        // 10 hours at 40.00: 200.00 above the straight rate, of which 100.00 is what the federal rule asks for.
        Assert.Equal(100m, Total(context));
    }

    [Fact]
    public async Task EachWeekStandsAlone_AndPremiumHoursBelowFortyDontCount()
    {
        // The first week has 44 hours with 8 paid at 1.5 (4 over 40); the second 36 hours with 4 at 1.5 (none over 40).
        var context = await CalculateAsync([Hours("reg", 36, 1), Hours("ot", 8, 3), Hours("reg", 32, 8), Hours("ot", 4, 9)]);

        Assert.Equal(40m, Total(context));
    }

    [Theory]
    [InlineData(true, OvertimeStatus.NonExempt, PayWorkerType.Employee)]
    [InlineData(false, OvertimeStatus.Exempt, PayWorkerType.Employee)]
    [InlineData(false, OvertimeStatus.NonExempt, PayWorkerType.Contractor)]
    public async Task APersonTheFederalRuleDoesntCover_HasNone(bool exemptFromFederal, OvertimeStatus status, PayWorkerType worker)
    {
        var context = await CalculateAsync([Hours("reg", 40, 1), Hours("ot", 10, 5)], profile =>
        {
            profile.ExemptFromFederalOvertime = exemptFromFederal;
            profile.OvertimeStatus = status;
            profile.WorkerType = worker;
        });

        Assert.Equal(0m, Total(context));
        Assert.True(QualifiedOvertime.IsRecorded([Statement(context)], _codes, context.Profile));
    }

    [Fact]
    public async Task AWeekThatBeganInThePeriodBefore_CountsItsHours()
    {
        // A period that starts on Wednesday 4 November: 24 hours of the week were paid before it, 26 are in it, 10 of
        // them at 1.5. The week has 50 hours, so 10 are over 40.
        var before = new PayStatement
        {
            ItemId = "before",
            Status = PayStatementStatus.Paid,
            PeriodStart = new DateOnly(2026, 10, 21),
            PeriodEnd = new DateOnly(2026, 11, 3),
            Lines = [new PayStatementLine { Type = PayLineType.Earning, PayCodeId = "reg", Hours = 24, Rate = 20, Amount = 480, RatedHours = [new PayLineRatedHours { Date = _sunday.AddDays(1), Hours = 12 }, new PayLineRatedHours { Date = _sunday.AddDays(2), Hours = 12 }] }],
        };
        var context = await CalculateAsync([Hours("reg", 16, 3), Hours("ot", 10, 5)], configure: context =>
        {
            context.PeriodStart = new DateOnly(2026, 11, 4);
            context.PeriodEnd = new DateOnly(2026, 11, 17);
            context.History = [before];
        });

        Assert.Equal(100m, Total(context));
    }

    [Fact]
    public async Task OvertimeWithNoHoursOrOfASalariedPerson_IsLeftForAPersonToCheck()
    {
        var amountOnly = await CalculateAsync([Hours("reg", 40, 1), new PayInput { PayCodeId = "ot", Amount = 300, SourceKind = "Test", SourceId = "1" }]);
        var salaried = await CalculateAsync([new PayInput { PayCodeId = "ot", Hours = 10, Rate = 25, Date = _sunday.AddDays(5), SourceKind = "Test", SourceId = "1" }], configure: context => context.Pay.PayBasis = CrestApps.OrchardCore.Staff.Models.StaffPayBasis.Salary);

        Assert.False(QualifiedOvertime.IsRecorded([Statement(amountOnly)], _codes, amountOnly.Profile));
        Assert.False(QualifiedOvertime.IsRecorded([Statement(salaried)], _codes, salaried.Profile));
    }

    [Fact]
    public void AStatementMadeBefore_IsWorkedOutFromItsHoursAndRates_AndAVoidCancelsIt()
    {
        PayStatement Old(string id, params PayStatementLine[] lines)
            => new() { ItemId = id, Status = PayStatementStatus.Paid, PeriodStart = _sunday, PeriodEnd = _sunday.AddDays(13), Lines = [.. lines] };

        // By day: 50 hours in the first week and 30 in the second.
        var byDay = Old("a",
            new PayStatementLine { Type = PayLineType.Earning, PayCodeId = "reg", Hours = 70, Rate = 20, Amount = 1400, RatedHours = [new() { Date = _sunday.AddDays(1), Hours = 40 }, new() { Date = _sunday.AddDays(8), Hours = 30 }] },
            new PayStatementLine { Type = PayLineType.Earning, PayCodeId = "ot", Hours = 10, Rate = 30, Amount = 300, RatedHours = [new() { Date = _sunday.AddDays(5), Hours = 10 }] });

        // Without days: 90 hours in two weeks are 10 over 80.
        var byPeriod = Old("b",
            new PayStatementLine { Type = PayLineType.Earning, PayCodeId = "reg", Hours = 80, Rate = 20, Amount = 1600 },
            new PayStatementLine { Type = PayLineType.Earning, PayCodeId = "ot", Hours = 10, Rate = 30, Amount = 300 });
        var reversal = Old("c", [.. byPeriod.Lines.Select(line => new PayStatementLine { Type = line.Type, PayCodeId = line.PayCodeId, Hours = -line.Hours, Rate = line.Rate, Amount = -line.Amount })]);

        reversal.VoidOf = "b";

        var profile = new EmployeePayProfile();

        Assert.Equal(100m, QualifiedOvertime.Of([byDay], _codes, profile, _rule));
        Assert.Equal(100m, QualifiedOvertime.Of([byPeriod], _codes, profile, _rule));
        Assert.Equal(-100m, QualifiedOvertime.Of([reversal], _codes, profile, _rule));
        Assert.Equal(100m, QualifiedOvertime.Of([byDay, byPeriod, reversal], _codes, profile, _rule));
        Assert.False(QualifiedOvertime.IsRecorded([byDay], _codes, profile));

        // A bonus paid later for those weeks raises their overtime: all of a time and a half premium qualifies.
        Assert.Equal(1m, QualifiedOvertime.ShareOf([byDay], _codes, profile, _rule));

        // The federal rule leaves the person out: nothing, and nothing to check.
        profile.ExemptFromFederalOvertime = true;
        Assert.Equal(0m, QualifiedOvertime.Of([byDay], _codes, profile, _rule));
        Assert.True(QualifiedOvertime.IsRecorded([byDay], _codes, profile));
    }

    [Fact]
    public async Task WithoutTheFiguresOnTheFederalRule_NothingIsRecorded_AndAnUpdateAddsThemOnce()
    {
        var context = await CalculateAsync([Hours("reg", 40, 1), Hours("ot", 10, 5)], configure: context => context.QualifiedOvertime = null);

        Assert.All(context.Lines, line => Assert.Null(line.QualifiedOvertime));
        Assert.False(QualifiedOvertime.IsRecorded([Statement(context)], _codes, context.Profile));

        // A federal rule from before the figures were on it, and one a site has changed.
        var rule = CrestApps.OrchardCore.Tests.Taxation.ShippedTaxRules.Read("united-states-2026").Rules.Single(rule => rule.TaxCode == "US-FIT");

        rule.Parameters.Remove("QualifiedOvertime.Hours");
        rule.Parameters["QualifiedOvertime.Premium"] = 0.6m;
        Assert.Null(QualifiedOvertime.RuleOn([rule], new DateOnly(2026, 11, 20)));
        Assert.True(CrestApps.OrchardCore.Taxation.Migrations.QualifiedOvertimeMigrations.Complete(rule, 40, 0.5m));
        Assert.Equal(new QualifiedOvertimeRule(40, 0.6m), QualifiedOvertime.RuleOn([rule], new DateOnly(2026, 11, 20)));
        Assert.False(CrestApps.OrchardCore.Taxation.Migrations.QualifiedOvertimeMigrations.Complete(rule, 40, 0.5m));
    }

    private static async Task<PayCalculationContext> CalculateAsync(PayInput[] inputs, Action<EmployeePayProfile> profile = null, Action<PayCalculationContext> configure = null)
    {
        var context = new PayCalculationContext
        {
            Profile = new EmployeePayProfile { StaffMemberId = "staff", EmployerId = "employer" },
            Employer = new Employer { Currency = "USD" },
            Schedule = new PaySchedule { Frequency = PayFrequency.Biweekly, WeekStart = DayOfWeek.Sunday },
            PeriodStart = _sunday,
            PeriodEnd = _sunday.AddDays(13),
            PayDate = _sunday.AddDays(19),
            Pay = new CrestApps.OrchardCore.Staff.Models.StaffPayRates { Rates = [new CrestApps.OrchardCore.Staff.Models.StaffPayRate { EffectiveFrom = new DateOnly(2020, 1, 1), HourlyRate = 20 }] },
            Codes = _codes,
            QualifiedOvertime = _rule,
            Inputs = [.. inputs],
        };

        profile?.Invoke(context.Profile);
        configure?.Invoke(context);

        IPayCalculationStep[] steps =
        [
            new EarningsPayCalculationStep(new PassThroughStringLocalizer<EarningsPayCalculationStep>()),
            new RegularRatePayCalculationStep(new PassThroughStringLocalizer<RegularRatePayCalculationStep>()),
            new QualifiedOvertimePayCalculationStep(),
        ];

        foreach (var step in steps.OrderBy(step => step.Order))
        {
            await step.ExecuteAsync(context, TestContext.Current.CancellationToken);
        }

        return context;
    }

    private static decimal Total(PayCalculationContext context)
        => QualifiedOvertime.Of([Statement(context)], _codes, context.Profile, _rule);

    private static PayStatement Statement(PayCalculationContext context)
        => new() { ItemId = "statement", Status = PayStatementStatus.Paid, PeriodStart = context.PeriodStart, PeriodEnd = context.PeriodEnd, Lines = [.. context.Lines] };

    private static PayInput Hours(string code, decimal hours, int day)
        => new() { PayCodeId = code, Hours = hours, Date = _sunday.AddDays(day), SourceKind = "Test", SourceId = $"{code}{day}" };

    private static PayCode Code(string id, string kind, decimal multiplier = 1)
    {
        var code = new PayCode { ItemId = id, Code = id.ToUpperInvariant(), Name = id, Class = PayCodeClass.Earning, Kind = kind, Multiplier = multiplier };

        code.Put(PayrollPayCodeSettingsExtensions.DefaultsFor(code));

        return code;
    }
}
