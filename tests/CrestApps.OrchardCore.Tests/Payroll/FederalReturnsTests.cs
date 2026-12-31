using System.Globalization;
using CrestApps.Core;
using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Core.TaxForms;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Taxation.Core.TaxForms;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Tests.Workforce;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CrestApps.OrchardCore.Tests.Payroll;

/// <summary>
/// When the taxes of Forms 941, 943 and 944 were owed, on the worked examples of the instructions of Schedule B (Form
/// 941); farm workers on Form 943 only; and an employer that moves between Forms 944 and 941.
/// </summary>
public sealed class FederalReturnsTests
{
    [Fact]
    public void ANegativeAmount_IsEnteredAsZero_AndLowersTheNext()
    {
        Assert.Equal([100m, 0m, 20m], FederalLiabilitySchedule.Entered([100, -30, 50]));

        // With nothing after it, it lowers the ones before.
        Assert.Equal([70m, 0m], FederalLiabilitySchedule.Entered([100, -30]));
        Assert.Equal([0m, 0m], FederalLiabilitySchedule.Entered([10, -30]));
    }

    [Fact]
    public async Task ScheduleBExample1_ABonusDay_HasItsOwnLine()
    {
        // Cedar Co., semiweekly: the last day of each month, and bonuses on December 24.
        await using var site = await Site.CreateAsync(DepositSchedules.SemiWeekly);

        await site.PayAsync("lee", (new DateOnly(2025, 10, 31), 8000), (new DateOnly(2025, 11, 30), 8000), (new DateOnly(2025, 12, 24), 3000), (new DateOnly(2025, 12, 31), 8000));

        var filing = await site.PrepareAsync(UnitedStatesTaxForms.Form941, 2025, 4);
        var schedule = Assert.Single(filing.Schedules);

        Assert.Equal("941-B", schedule.Name);
        Assert.Equal(["10/31", "11/30", "12/24", "12/31"], Days(schedule));

        // For a channel that reads the table, whatever the language of the person who prepared it.
        Assert.Equal(["2025-10-31", "2025-11-30", "2025-12-24", "2025-12-31"], schedule.Rows.Where(row => row.Key is not null).Select(row => row.Key));
        Assert.Equal((27000m, "27000.00"), (filing.Boxes["12"], schedule.Totals[0]));
    }

    [Fact]
    public async Task ScheduleBExample2_EveryOtherFriday_AddsUpToLine12()
    {
        // Fir Co., semiweekly: 20,000.00 on each of seven Fridays.
        await using var site = await Site.CreateAsync(DepositSchedules.SemiWeekly);
        DateOnly[] fridays = [new(2025, 4, 4), new(2025, 4, 18), new(2025, 5, 2), new(2025, 5, 16), new(2025, 5, 30), new(2025, 6, 13), new(2025, 6, 27)];

        await site.PayAsync("lee", [.. fridays.Select(day => (day, 20000m))]);

        var filing = await site.PrepareAsync(UnitedStatesTaxForms.Form941, 2025, 2);
        var schedule = Assert.Single(filing.Schedules);

        Assert.Equal(["4/4", "4/18", "5/2", "5/16", "5/30", "6/13", "6/27"], Days(schedule));
        Assert.Equal(["40000.00", "60000.00", "40000.00"], schedule.Rows.Where(row => row.Label.StartsWith("Total", StringComparison.Ordinal)).Select(row => row.Amounts[0]));
        Assert.Equal((140000m, "140000.00"), (filing.Boxes["12"], schedule.Totals[0]));
    }

    [Fact]
    public async Task ScheduleBExample3_AMonthlyDepositorThatOwes100000_ListsTheWholeQuarterByDay()
    {
        // Elm Co., monthly: 2,000.00 on April 18, then 110,000.00 every Friday.
        await using var site = await Site.CreateAsync(DepositSchedules.Monthly);
        DateOnly[] fridays = [new(2025, 4, 25), new(2025, 5, 2), new(2025, 5, 9), new(2025, 5, 16), new(2025, 5, 23), new(2025, 5, 30), new(2025, 6, 6), new(2025, 6, 13), new(2025, 6, 20), new(2025, 6, 27)];

        await site.PayAsync("lee", [(new DateOnly(2025, 4, 18), 2000m), .. fridays.Select(day => (day, 110000m))]);

        var filing = await site.PrepareAsync(UnitedStatesTaxForms.Form941, 2025, 2);
        var schedule = Assert.Single(filing.Schedules);

        Assert.Equal("941-B", schedule.Name);
        Assert.Equal(["2000.00", "110000.00", "112000.00"], schedule.Rows.Take(3).Select(row => row.Amounts[0]));
        Assert.Equal("1102000.00", schedule.Totals[0]);
        Assert.Contains(filing.Notes, note => note.Contains("semiweekly depositor from the next day", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AMonthlyDepositor_HasLine16_AndASmallLiabilityHasNeither()
    {
        await using var site = await Site.CreateAsync(DepositSchedules.Monthly);

        await site.PayAsync("lee", (new DateOnly(2026, 1, 9), 1000), (new DateOnly(2026, 1, 23), 1000), (new DateOnly(2026, 3, 6), 1000), (new DateOnly(2026, 4, 10), 2499.99m));

        var filing = await site.PrepareAsync(UnitedStatesTaxForms.Form941, 2026, 1);
        var schedule = Assert.Single(filing.Schedules);

        Assert.Equal("Monthly", schedule.Name);
        Assert.Equal(["2000.00", "0.00", "1000.00"], schedule.Rows.Select(row => row.Amounts[0]));
        Assert.Equal(["1", "2", "3"], schedule.Rows.Select(row => row.Key));
        Assert.Equal("3000.00", schedule.Totals[0]);
        Assert.Empty((await site.PrepareAsync(UnitedStatesTaxForms.Form941, 2026, 2)).Schedules);
    }

    [Fact]
    public async Task AFilerMovedFrom944To941_IsToldWhichFormIsForWhichYear()
    {
        await using var site = await Site.CreateAsync(DepositSchedules.Monthly, employer => employer.Put(new UnitedStatesEmployerSettings { Form944Years = [2026] }));

        await site.PayAsync("lee", (new DateOnly(2026, 2, 6), 1500), (new DateOnly(2026, 11, 6), 1500), (new DateOnly(2027, 2, 5), 3000));

        var in2026 = await site.PrepareAsync(UnitedStatesTaxForms.Form944, 2026, 0);

        Assert.Empty(in2026.Notes);
        Assert.Equal(3000m, in2026.Boxes["9"]);

        // Line 13 has the twelve months.
        Assert.Equal(12, Assert.Single(in2026.Schedules).Rows.Count);
        Assert.Contains((await site.PrepareAsync(UnitedStatesTaxForms.Form941, 2026, 1)).Notes, note => note.Contains("files Form 944", StringComparison.Ordinal));

        // From 2027 on it files Form 941 again.
        Assert.Empty((await site.PrepareAsync(UnitedStatesTaxForms.Form941, 2027, 1)).Notes);
        Assert.Contains((await site.PrepareAsync(UnitedStatesTaxForms.Form944, 2027, 0)).Notes, note => note.Contains("don't say it files Form 944", StringComparison.Ordinal));
    }

    [Fact]
    public async Task FarmWorkers_AreOnForm943Only_WithTheirOwnDeposits()
    {
        await using var site = await Site.CreateAsync(DepositSchedules.Monthly);

        await site.AddFarmWorkerAsync();
        await site.PayWagesAsync("lee", new DateOnly(2026, 3, 13), 5000);
        await site.PayWagesAsync("farm", new DateOnly(2026, 3, 13), 10000);

        await site.RunAsync(async services =>
        {
            var deposits = services.GetRequiredService<ITaxDepositManager>();
            var deposit = await deposits.NewAsync();

            deposit.EmployerId = site.EmployerId;
            deposit.Jurisdiction = "US";
            deposit.Group = TaxLiabilityGroups.FarmWithholding;
            deposit.PeriodStart = new DateOnly(2026, 3, 1);
            deposit.PeriodEnd = new DateOnly(2026, 3, 31);
            deposit.Amount = 1000;
            deposit.PaidOn = new DateOnly(2026, 4, 15);
            await deposits.CreateAsync(deposit);

            return true;
        });

        var farm = await site.PrepareAsync(UnitedStatesTaxForms.Form943, 2026, 0);

        // 10,000.00 at 12.4% and 2.9%, with 700.00 of income tax: 2,230.00 owed, 1,000.00 of it deposited.
        Assert.Equal((1m, 10000m, 1240m, 290m, 700m), (farm.Boxes["1"], farm.Boxes["2"], farm.Boxes["3"], farm.Boxes["5"], farm.Boxes["8"]));
        Assert.Equal((2230m, 0m, 2230m, 1000m, 1230m), (farm.Boxes["9"], farm.Boxes["10"], farm.Boxes["13"], farm.Boxes["14"], farm.Boxes["15"]));

        // Form 941 has the other person only, and its deposits are apart; the W-2s have both.
        var quarter = await site.PrepareAsync(UnitedStatesTaxForms.Form941, 2026, 1);

        Assert.Equal((5000m, 0m), (quarter.Boxes["2"], quarter.Boxes["13"]));
        Assert.Equal(2, (await site.PrepareAsync(UnitedStatesTaxForms.FormW2, 2026, 0)).People.Count);

        var periods = await site.RunAsync(services => services.GetRequiredService<ITaxLiabilityService>().ListAsync(site.EmployerId, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31)));

        Assert.Equal((2230m, 1000m), (periods.Single(period => period.Group == TaxLiabilityGroups.FarmWithholding).Owed, periods.Single(period => period.Group == TaxLiabilityGroups.FarmWithholding).Deposited));
        Assert.Equal((1115m, 0m), (periods.Single(period => period.Group == TaxLiabilityGroups.Withholding).Owed, periods.Single(period => period.Group == TaxLiabilityGroups.Withholding).Deposited));
    }

    [Fact]
    public void AReminder_IsForTheReturnsTheEmployerFiles()
    {
        var employee = new EmployeePayProfile();
        var farmWorker = new EmployeePayProfile { FarmWorker = true };
        var contractor = new EmployeePayProfile { WorkerType = PayWorkerType.Contractor };
        var employer = new Employer();
        var moved = new Employer();

        moved.Put(new UnitedStatesEmployerSettings { Form944Years = [2026] });

        Assert.Equal([UnitedStatesTaxForms.Form940, UnitedStatesTaxForms.Form941, UnitedStatesTaxForms.FormW2], Expected(employer, employee));
        Assert.Equal([UnitedStatesTaxForms.Form940, UnitedStatesTaxForms.Form944, UnitedStatesTaxForms.FormW2], Expected(moved, employee));
        Assert.Equal([UnitedStatesTaxForms.Form940, UnitedStatesTaxForms.Form943, UnitedStatesTaxForms.FormW2], Expected(employer, farmWorker));
        Assert.Equal([UnitedStatesTaxForms.Form1099Nec, UnitedStatesTaxForms.Form945], Expected(employer, contractor));

        static List<string> Expected(Employer employer, EmployeePayProfile paid)
            => [.. PayrollTaxFormRecipes.Forms(PayrollTaxFormRecipes.UnitedStates)
                .Select(form => PayrollTaxFormRecipes.Form(PayrollTaxFormRecipes.UnitedStates, form["Name"]!.GetValue<string>()))
                .Where(form => new PayrollTaxFormFiling(form, PayrollTaxFormRecipes.Functions(), new PassThroughStringLocalizer<TaxForm>()).IsExpected(employer, 2026, [paid]))
                .Select(form => form.Name)
                .Order(StringComparer.Ordinal)];
    }

    [Fact]
    public async Task AYearOfForm944_HasFourDigits()
    {
        await using var site = await Site.CreateAsync(DepositSchedules.Monthly);

        var (bad, good) = await site.RunAsync(async services =>
        {
            var employers = services.GetRequiredService<IEmployerManager>();
            var employer = await employers.FindByIdAsync(site.EmployerId);

            employer.Put(new UnitedStatesEmployerSettings { Form944Years = [26] });

            var refused = await employers.ValidateAsync(employer);

            employer.Put(new UnitedStatesEmployerSettings { Form944Years = [2026, 2027] });

            return (refused, await employers.ValidateAsync(employer));
        });

        Assert.Contains(bad.Errors, error => error.MemberNames.Contains(nameof(UnitedStatesEmployerSettings.Form944Years)));
        Assert.True(good.Succeeded, string.Join(" ", good.Errors.Select(error => error.ErrorMessage)));
    }

    private static IEnumerable<string> Days(PayrollFilingSchedule schedule)
        => schedule.Rows
            .Where(row => DateOnly.TryParse(row.Label, CultureInfo.CurrentCulture, out _))
            .Select(row => DateOnly.Parse(row.Label, CultureInfo.CurrentCulture).ToString("M/d", CultureInfo.InvariantCulture));

    /// <summary>
    /// A site with United States Payroll Filings on, its forms and an employer with one person, Lee.
    /// </summary>
    internal sealed class Site : IAsyncDisposable
    {
        private readonly CalendarTestHarness _harness;
        private readonly Dictionary<string, (string StaffMemberId, string ProfileId)> _people = new(StringComparer.Ordinal);
        private string _scheduleId;
        private string _salaryCodeId;
        private string _runId;
        private int _number;

        private Site(CalendarTestHarness harness)
        {
            _harness = harness;
        }

        public string EmployerId { get; private set; }

        public static async Task<Site> CreateAsync(string depositSchedule, Action<Employer> configure = null)
        {
            var site = new Site(await PayRunTests.CreateHarnessAsync(services =>
            {
                services.AddPayrollFilingsCore().AddTaxFormFunctions<UnitedStatesTaxFormFunctions>();
                services.TryAddEnumerable(ServiceDescriptor.Scoped<IPayrollFilingContributor, FederalLiabilitySchedule>());
                services.TryAddEnumerable(ServiceDescriptor.Scoped<IPayrollFilingContributor, FederalCorrections>());
            }));
            var setup = await PayRunTests.SetUpAsync(site._harness);

            site.EmployerId = setup.EmployerId;
            site._runId = setup.RunId;
            site._salaryCodeId = setup.BonusCodeId;
            await PayrollTaxFormRecipes.SeedAsync(site._harness, PayrollTaxFormRecipes.UnitedStates);

            await site._harness.RunAsync(async services =>
            {
                var employers = services.GetRequiredService<IEmployerManager>();
                var employer = await employers.FindByIdAsync(setup.EmployerId);
                var profile = (await services.GetRequiredService<IPayProfileManager>().ListByEmployersAsync([setup.EmployerId])).Single();

                employer.Registrations = [new EmployerTaxRegistration { Jurisdiction = "US", AccountId = "12-3456789", DepositFrequency = depositSchedule }];
                configure?.Invoke(employer);
                await employers.UpdateAsync(employer);
                site._scheduleId = profile.PayScheduleId;
                site._people["lee"] = (profile.StaffMemberId, profile.ItemId);
            });

            return site;
        }

        public Task<T> RunAsync<T>(Func<IServiceProvider, Task<T>> work)
            => _harness.RunAsync(work);

        public async Task AddFarmWorkerAsync()
        {
            var worker = await WorkforceTests.AddWorkerAsync(_harness, "Farrah Field", worker => worker.EmployeeNumber = "1003");

            await _harness.RunAsync(async services =>
            {
                var profiles = services.GetRequiredService<IPayProfileManager>();
                var profile = await profiles.NewAsync();

                profile.StaffMemberId = worker.ItemId;
                profile.EmployerId = EmployerId;
                profile.PayScheduleId = _scheduleId;
                profile.FarmWorker = true;
                profile.Distribution = [new NetPayRow { Method = NetPayMethod.Check, Split = NetPaySplit.Remainder }];
                await services.GetRequiredService<IPayProfileService>().SetTaxIdAsync(profile, "987654321");
                await profiles.CreateAsync(profile);
                _people["farm"] = (worker.ItemId, profile.ItemId);
            });
        }

        /// <summary>Pays days whose federal taxes are given, all of them income tax.</summary>
        public Task PayAsync(string person, params (DateOnly Day, decimal Taxes)[] days)
            => _harness.RunAsync(async services =>
            {
                foreach (var (day, taxes) in days)
                {
                    await AddAsync(services, person, day, taxes * 4, [Tax(UnitedStatesTaxCodes.IncomeTax, taxes * 4, taxes)]);
                }
            });

        /// <summary>Pays wages with 7% of income tax and both sides of Social Security and Medicare.</summary>
        public Task PayWagesAsync(string person, DateOnly day, decimal wages, decimal? socialSecurityWages = null)
            => _harness.RunAsync(services => AddAsync(services, person, day, wages,
            [
                Tax(UnitedStatesTaxCodes.IncomeTax, wages, wages * 0.07m),
                Tax(UnitedStatesTaxCodes.SocialSecurity, socialSecurityWages ?? wages, (socialSecurityWages ?? wages) * 0.062m),
                Tax(UnitedStatesTaxCodes.SocialSecurityEmployer, socialSecurityWages ?? wages, (socialSecurityWages ?? wages) * 0.062m, PayLinePayer.Employer),
                Tax(UnitedStatesTaxCodes.Medicare, wages, wages * 0.0145m),
                Tax(UnitedStatesTaxCodes.MedicareEmployer, wages, wages * 0.0145m, PayLinePayer.Employer),
            ]));

        public Task<PayrollFiling> PrepareAsync(string form, int year, int quarter)
            => _harness.RunAsync(async services =>
            {
                var result = await services.GetRequiredService<IPayrollFilingService>().PrepareAsync(await services.GetRequiredService<IEmployerManager>().FindByIdAsync(EmployerId), form, year, quarter, Filer);

                Assert.True(result.Succeeded, string.Join(" ", result.Errors));

                return result.Filing;
            });

        public static System.Security.Claims.ClaimsPrincipal Filer => CalendarTestHarness.User("filer", PayrollPermissions.ManagePayrollFilings.Name);

        public ValueTask DisposeAsync()
            => _harness.DisposeAsync();

        private async Task AddAsync(IServiceProvider services, string person, DateOnly day, decimal gross, List<PayStatementLine> taxes)
        {
            var (staffMemberId, profileId) = _people[person];

            await services.GetRequiredService<PayStatementStore>().CreateAsync(new PayStatement
            {
                ItemId = $"{person}{day:yyyyMMdd}{++_number}".PadRight(26, '0')[..26],
                Number = "S" + _number.ToString(CultureInfo.InvariantCulture),
                RunId = _runId,
                EmployerId = EmployerId,
                StaffMemberId = staffMemberId,
                ProfileId = profileId,
                PeriodStart = day.AddDays(-13),
                PeriodEnd = day,
                PayDate = day,
                Status = PayStatementStatus.Paid,
                Currency = "USD",
                Gross = gross,
                Snapshot = new PayStatementSnapshot { EmployeeName = person },
                Lines = [new PayStatementLine { Type = PayLineType.Earning, PayCodeId = _salaryCodeId, Amount = gross }, .. taxes],
            });
        }

        private static PayStatementLine Tax(string code, decimal wages, decimal amount, PayLinePayer payer = PayLinePayer.Employee)
            => new() { Type = PayLineType.Tax, TaxCode = code, TaxCategory = code == UnitedStatesTaxCodes.IncomeTax ? IncomeTaxCategories.IncomeTax : IncomeTaxCategories.SocialInsurance, Jurisdiction = "US", Payer = payer, TaxableWages = wages, SubjectWages = wages, Amount = amount };
    }
}
