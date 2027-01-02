using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.Payroll.Core.Calculation;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CrestApps.OrchardCore.Tests.Payroll;

/// <summary>
/// What a pay tells the tax rules about where the person lived and worked, and about the size and the plans of the company.
/// </summary>
public sealed class PayrollTaxPlacesTests
{
    private static readonly DateOnly _payDate = new(2027, 6, 15);

    [Fact]
    public void HoursAtAnotherSite_SplitThePayByPlace_AndHoursWithNoSiteAreAtThePersonsOwn()
    {
        var request = Request(context =>
        {
            context.Lines.AddRange([Hours(30, null), Hours(10, "macon"), Hours(40, "mobile")]);
        });

        Assert.Equal([(40m, 0.5m, "US-GA"), (40m, 0.5m, "US-AL")], request.Places.Select(place => (place.Hours ?? 0, place.Share, place.Jurisdictions[^1])));
        Assert.Equal("US-GA", request.UnemploymentJurisdiction);
    }

    [Fact]
    public void HoursAllAtThePersonsOwnSite_OrNoHours_AreNotSplit()
    {
        Assert.Empty(Request(context => context.Lines.AddRange([Hours(80, null)])).Places);
        Assert.Empty(Request(context => context.Lines.AddRange([Hours(40, "macon"), Hours(40, null)])).Places);
        Assert.Empty(Request(_ => { }).Places);
    }

    [Fact]
    public void AllTheHoursAtAnotherSite_AreEarnedThere()
    {
        var place = Assert.Single(Request(context => context.Lines.AddRange([Hours(80, "mobile")])).Places);

        Assert.Equal((1m, "US-AL"), (place.Share, place.Jurisdictions[^1]));
    }

    [Fact]
    public void Leave_CountsInThePartOfAPlace_AndNotInItsHoursWorked()
    {
        var request = Request(context => context.Lines.AddRange([Hours(40, "mobile"), Hours(40, null, "PTO")]));

        Assert.Equal([(40m, 0.5m, "US-AL"), (0m, 0.5m, "US-GA")], request.Places.Select(place => (place.Hours ?? 0, place.Share, place.Jurisdictions[^1])));
        Assert.Equal(40m, request.Hours);
    }

    [Fact]
    public void PayForAnEarlierPeriod_AndAPremiumOnTheSameHours_MoveNoPay()
    {
        var earlier = Hours(40, "mobile");

        earlier.RetroFor = "statement";

        Assert.Empty(Request(context => context.Lines.AddRange([Hours(80, null), Hours(40, "mobile", "SHIFT"), earlier])).Places);
    }

    [Theory]
    [InlineData(null, 10)]
    [InlineData(20, 20)]
    public void ASalaryWithFewHoursLoggedElsewhere_IsEarnedAtThePersonsOwnSiteForTheRest(int? contracted, int percent)
    {
        // Two weeks: 80 hours of a full-time contract, 40 of a half-time one.
        var request = Request(context =>
        {
            context.ContractedHoursPerWeek = contracted;
            context.Lines.AddRange([new PayStatementLine { Type = PayLineType.Earning, PayCodeId = "SAL", Amount = 2000 }, Hours(8, "mobile")]);
        });

        Assert.Equal([("US-AL", percent / 100m), ("US-GA", 1 - (percent / 100m))], request.Places.Select(place => (place.Jurisdictions[^1], place.Share)));
    }

    [Fact]
    public void HoursOfASalariedPersonWithNoRate_StillSayWhereTheyWorked()
    {
        // The salary pays them, so they have no line.
        var request = Request(context =>
        {
            context.Lines.Add(new PayStatementLine { Type = PayLineType.Earning, PayCodeId = "SAL", Amount = 2000 });
            context.Inputs = [new PayInput { PayCodeId = "REG", Hours = 20, Allocation = new PayInputAllocation { SiteTeamId = "mobile" } }];
        });

        Assert.Equal([("US-AL", 0.25m), ("US-GA", 0.75m)], request.Places.Select(place => (place.Jurisdictions[^1], place.Share)));
    }

    [Theory]
    [InlineData(null, 80)]
    [InlineData(20, 40)]
    public void ASalaryWithNoHours_IsForTheHoursOfTheContract(int? contracted, int hours)
    {
        var request = Request(context =>
        {
            context.ContractedHoursPerWeek = contracted;
            context.Lines.Add(Salary());
        });

        Assert.Equal(hours, request.Hours);
        Assert.Empty(request.Places);
    }

    [Fact]
    public void HoursRecordedForASalary_CountOnce_LeaveIsntWorked_AndOvertimeComesOnTop()
    {
        static decimal? Worked(params PayInput[] inputs)
            => Request(context =>
            {
                context.Lines.Add(Salary());
                context.Inputs = [.. inputs];
            }).Hours;

        Assert.Equal(80m, Worked(new PayInput { PayCodeId = "REG", Hours = 80 }));
        Assert.Equal(90m, Worked(new PayInput { PayCodeId = "REG", Hours = 90 }));
        Assert.Equal(56m, Worked(new PayInput { PayCodeId = "PTO", Hours = 24 }));
        Assert.Equal(85m, Worked(new PayInput { PayCodeId = "OT", Hours = 5 }));
    }

    [Fact]
    public void LeavePaidOut_TakesNoHoursFromTheContract_AndAPeriodOfLeaveHasZero()
    {
        var payout = Hours(40, null, "PTO");

        payout.Sources = [new PayInputReference(PayrollConstants.TimeOffPayoutSourceKind, "1")];

        Assert.Equal(80m, Request(context => context.Lines.AddRange([Salary(), payout])).Hours);
        Assert.Equal(80m, Request(context =>
        {
            context.Lines.Add(Salary());
            context.Inputs = [new PayInput { SourceKind = PayrollConstants.TimeOffPayoutSourceKind, PayCodeId = "PTO", Hours = 40 }];
        }).Hours);
        Assert.Equal(0m, Request(context =>
        {
            context.Lines.Add(Salary());
            context.Inputs = [new PayInput { PayCodeId = "PTO", Hours = 80 }];
        }).Hours);
        Assert.Equal(0m, Request(context => context.Lines.Add(Hours(80, null, "PTO"))).Hours);

        // A bonus is for no hours of its own; a commission is for work, whose hours are missing until they are entered.
        static PayStatementLine Amount(string code, decimal? hours = null)
            => new() { Type = PayLineType.Earning, PayCodeId = code, Amount = 500, Hours = hours };

        Assert.Equal(0m, Request(context => context.Lines.AddRange([Hours(80, null, "PTO"), Amount("BONUS")])).Hours);
        Assert.Equal(0m, Request(context => context.Lines.AddRange([Hours(80, null, "PTO"), Amount("PTO")])).Hours);
        Assert.Null(Request(context => context.Lines.AddRange([Hours(80, null, "PTO"), Amount("COMM")])).Hours);
        Assert.Equal(0m, Request(context => context.Lines.AddRange([Hours(80, null, "PTO"), Amount("COMM"), Amount("REG", 0)])).Hours);

        // Work paid with no hours: they are missing.
        Assert.Null(Request(context => context.Lines.Add(new PayStatementLine { Type = PayLineType.Earning, PayCodeId = "REG", Amount = 500 })).Hours);
    }

    [Fact]
    public void LeavePaidOut_DoesntChangeThePartOfTheSalaryEarnedElsewhere()
    {
        // 2,000.00 for 80 hours, 20 of them in Alabama, and 40 hours of leave paid out at the same rate: 500.00 is Alabama's.
        var payout = Hours(40, null, "PTO");

        payout.Amount = 1000;
        payout.Sources = [new PayInputReference(PayrollConstants.TimeOffPayoutSourceKind, "1")];

        var request = Request(context =>
        {
            context.Lines.AddRange([Salary(), payout]);
            context.Inputs = [new PayInput { PayCodeId = "REG", Hours = 20, Allocation = new PayInputAllocation { SiteTeamId = "mobile" } }];
        });
        var alabama = Assert.Single(request.Places, place => place.Jurisdictions[^1] == "US-AL");

        Assert.Equal((500m, 20m, 80m), (Math.Round(3000 * alabama.Share, 2), alabama.Hours, request.Hours));
    }

    [Theory]
    [InlineData(true, true, 80)]
    [InlineData(false, true, null)]
    [InlineData(true, false, 80)]
    [InlineData(false, false, null)]
    public void ASalaryAmount_HasTheContractsHoursOnlyWhereTheRunPaysSalaries(bool paysSalaries, bool entered, int? hours)
        => Assert.Equal(hours, Request(context =>
        {
            // One worked out from a net amount has no source.
            var salary = Salary();

            salary.Sources = entered ? [new PayInputReference("PayRun", "1")] : [];
            context.IncludeSalary = paysSalaries;
            context.Lines.Add(salary);
        }).Hours);

    [Theory]
    [InlineData(null, null)]
    [InlineData(0, 0)]
    [InlineData(12, 12)]
    public void ASalaryAmountOnARunWithoutSalaries_HasTheHoursEnteredForIt(int? entered, int? hours)
    {
        PayCalculationContext context = null;
        var request = Request(calculation =>
        {
            context = calculation;
            context.IncludeSalary = false;
            context.Pay = new StaffPayRates { PayBasis = StaffPayBasis.Salary };
            context.Lines.Add(Salary());

            if (entered is not null)
            {
                context.Inputs = [new PayInput { PayCodeId = "REG", Hours = entered }];
            }
        });
        var statement = new PayStatement();

        SalariedHours.Write(context, statement);

        Assert.Equal(hours, request.Hours);
        Assert.Equal(hours, statement.SalariedHours);
    }

    [Fact]
    public void AStatementsHours_AreUsedWhenItsTaxesAreAskedAgain()
    {
        var statement = new PayStatement
        {
            SalariedHours = 80,
            SalariedHoursWorked = 56,
            SalariedHoursAtSites = [new PaySiteHours { SiteTeamId = "mobile", Hours = 20, Worked = 20 }],
        };
        var request = Request(context =>
        {
            context.ContractedHoursPerWeek = 10;
            context.Lines.Add(Salary());
            context.SalariedHours = SalariedHours.On(statement);
        });

        Assert.Equal(56m, request.Hours);
        Assert.Equal([("US-AL", 0.25m), ("US-GA", 0.75m)], request.Places.OrderBy(place => place.Share).Select(place => (place.Jurisdictions[^1], place.Share)));

        // A salary whose hours all have a line has none more, whatever the contract says now.
        Assert.Equal(0, Request(context =>
        {
            context.Lines.Add(Salary());
            context.SalariedHours = SalariedHours.On(new PayStatement { SalariedHours = 0, SalariedHoursWorked = 0 });
        }).Hours);
        Assert.Null(SalariedHours.On(new PayStatement()));
    }

    [Fact]
    public void SomeoneHiredInThePeriod_HasTheHoursOfTheirDays()
        => Assert.Equal(40m, Request(context =>
        {
            context.PeriodStart = new DateOnly(2027, 5, 31);
            context.PeriodEnd = new DateOnly(2027, 6, 13);
            context.HireDate = new DateOnly(2027, 6, 7);
            context.Lines.Add(Salary());
        }).Hours);

    [Fact]
    public void ABonusAlone_HasNoHours_AndLeaveAloneHasZero()
    {
        static decimal? Of(string code)
            => Request(context => context.Lines.Add(new PayStatementLine { Type = PayLineType.Earning, PayCodeId = code, Amount = 500 })).Hours;

        Assert.Null(Of("BONUS"));
        Assert.Equal(0m, Of("PTO"));
    }

    [Fact]
    public void TheStateOnTheProfile_InsuresThePerson_WhereverTheyWork()
    {
        var request = Request(context =>
        {
            context.Profile.UnemploymentJurisdiction = "US-TN";
            context.Profile.ExemptPrograms = ["US-CO-FAMLI"];
        });

        Assert.Equal("US-TN", request.UnemploymentJurisdiction);
        Assert.Equal(["US-CO-FAMLI"], request.ExemptPrograms);
    }

    [Fact]
    public void TheCompanysSizeAndPlans_AreThoseOfThePayDate()
    {
        var request = Request(context => context.Employer = new Employer
        {
            Headcounts =
            [
                new EmployerHeadcount { Jurisdiction = "US-CO", Employees = 12, EffectiveFrom = new DateOnly(2027, 1, 1) },
                new EmployerHeadcount { Jurisdiction = "US-CO", Employees = 9, EffectiveFrom = new DateOnly(2026, 1, 1) },
                new EmployerHeadcount { Jurisdiction = "US-CO", Employees = 40, EffectiveFrom = _payDate.AddDays(1) },
            ],
            PrivatePlans =
            [
                new EmployerPrivatePlan { Program = "US-CO-FAMLI", Approval = "A1", EffectiveFrom = _payDate },
                new EmployerPrivatePlan { Program = "US-NJ-TDI", Approval = "A2", EffectiveFrom = new DateOnly(2026, 1, 1), EffectiveTo = _payDate.AddDays(-1) },
                new EmployerPrivatePlan { Program = "US-NJ-FLI", Approval = "A3", EffectiveFrom = _payDate.AddDays(1) },
            ],
        });

        Assert.Equal(12, request.PayerFacts.EmployeesIn("US-CO"));
        Assert.Null(request.PayerFacts.EmployeesIn("US-NJ"));
        Assert.Equal(["US-CO-FAMLI"], request.PayerFacts.PrivatePlans);
    }

    [Fact]
    public void AMove_KeepsTheEarlierAddress_ForTheDaysBeforeIt()
    {
        var profile = new EmployeePayProfile { HomeAddress = new Address { Region = "GA", Country = "US" } };

        profile.MoveTo(new Address { Region = "AL", Country = "US" }, new DateOnly(2027, 4, 1));
        profile.MoveTo(new Address { Region = "TN", Country = "US" }, new DateOnly(2027, 9, 1));

        Assert.Equal(
            ["GA", "GA", "AL", "AL", "TN"],
            new[] { new DateOnly(2026, 1, 1), new DateOnly(2027, 3, 31), new DateOnly(2027, 4, 1), new DateOnly(2027, 8, 31), new DateOnly(2027, 9, 1) }.Select(day => profile.HomeAddressOn(day).Region));
        Assert.Equal("TN", profile.HomeAddress.Region);

        // A correction of the address on file changes no other one.
        profile.MoveTo(new Address { Region = "KY", Country = "US" }, firstDay: null);

        Assert.Equal(["AL", "KY"], new[] { new DateOnly(2027, 8, 31), new DateOnly(2027, 9, 1) }.Select(day => profile.HomeAddressOn(day).Region));
    }

    private static PayStatementLine Salary()
        => new() { Type = PayLineType.Earning, PayCodeId = "SAL", Amount = 2000 };

    private static PayStatementLine Hours(decimal hours, string site, string code = "REG")
        => new() { Type = PayLineType.Earning, PayCodeId = code, Hours = hours, Amount = hours * 20, Allocation = site is null ? null : new PayInputAllocation { SiteTeamId = site } };

    private static readonly Dictionary<string, PayCode> _codes = new[]
    {
        new PayCode { ItemId = "REG", Code = "REG", Class = PayCodeClass.Earning, Kind = PayCodeKinds.Regular },
        new PayCode { ItemId = "OT", Code = "OT", Class = PayCodeClass.Earning, Kind = PayCodeKinds.Overtime, Multiplier = 1.5m },
        new PayCode { ItemId = "PTO", Code = "PTO", Class = PayCodeClass.Earning, Kind = PayCodeKinds.PaidTimeOff },
        new PayCode { ItemId = "SHIFT", Code = "SHIFT", Class = PayCodeClass.Earning, Kind = PayCodeKinds.ShiftDifferential, PremiumPerHour = 2 },
        new PayCode { ItemId = "BONUS", Code = "BONUS", Class = PayCodeClass.Earning, Kind = PayCodeKinds.Bonus },
        new PayCode { ItemId = "COMM", Code = "COMM", Class = PayCodeClass.Earning, Kind = PayCodeKinds.Commission },
        new PayCode { ItemId = "SAL", Code = "SAL", Class = PayCodeClass.Earning, Kind = PayCodeKinds.Salary },
    }.ToDictionary(code => code.ItemId, StringComparer.Ordinal);

    // Someone whose own site is in Georgia, of a company with a second site there and one in Alabama.
    private static IncomeTaxRequest Request(Action<PayCalculationContext> set)
    {
        var context = new PayCalculationContext
        {
            Profile = new EmployeePayProfile(),
            Codes = _codes,
            PayDate = _payDate,
            WorkJurisdictions = ["US", "US-GA"],
            SiteJurisdictions = new Dictionary<string, IList<string>> { ["macon"] = ["US", "US-GA"], ["mobile"] = ["US", "US-AL"] },
        };

        set(context);

        return new TaxesPayCalculationStep([], Options.Create(new IncomeTaxCategoryOptions()), new ServiceCollection().BuildServiceProvider(), new PassThroughStringLocalizer<TaxesPayCalculationStep>()).Request(context);
    }
}
