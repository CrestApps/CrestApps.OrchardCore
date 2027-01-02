using System.Globalization;
using System.Text.Json;
using CrestApps.OrchardCore.Ach.Services;
using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.Payroll.Core.Models;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Core.TaxForms;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Taxation.Core;
using CrestApps.OrchardCore.Taxation.Core.TaxForms;
using CrestApps.OrchardCore.Taxation.Core.UnitedStates;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Taxation;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Documents;
using OrchardCore.Modules;
using OrchardCore.Notifications;
using OrchardCore.Notifications.Models;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Tests.Payroll;

/// <summary>
/// The deposit rules and the tax calendar: the worked examples of Publication 15 (2027), section 11 and 14, the legal
/// holidays its editions list, the schedules of the states, the lookback and what the calendar and the reminder tell.
/// </summary>
public sealed class TaxDepositTests
{
    private static readonly TaxDepositCalendar _calendar = new(new FederalReserveBankingCalendar());
    private static readonly DateOnly _early = new(2027, 1, 2);

    [Theory]
    [InlineData(2021, "01-01 01-18 01-20 02-15 04-16 05-31 07-05 09-06 10-11 11-11 11-25 12-24 12-31")]
    [InlineData(2023, "01-02 01-16 02-20 04-17 05-29 06-19 07-04 09-04 10-09 11-10 11-23 12-25")]
    [InlineData(2024, "01-01 01-15 02-19 04-16 05-27 06-19 07-04 09-02 10-14 11-11 11-28 12-25")]
    [InlineData(2025, "01-01 01-20 02-17 04-16 05-26 06-19 07-04 09-01 10-13 11-11 11-27 12-25")]
    [InlineData(2027, "01-01 01-18 02-15 04-16 05-31 06-18 07-05 09-06 10-11 11-11 11-25 12-24 12-31")]
    [InlineData(2026, "01-01 01-19 02-16 04-16 05-25 06-19 07-03 09-07 10-12 11-11 11-26 12-25")]
    [InlineData(2028, "01-17 02-21 04-17 05-29 06-19 07-04 09-04 10-09 11-10 11-23 12-25")]
    [InlineData(2029, "01-01 01-15 01-19 02-19 04-16 05-28 06-19 07-04 09-03 10-08 11-12 11-22 12-25")]
    [InlineData(2030, "01-01 01-21 02-18 04-16 05-27 06-19 07-04 09-02 10-14 11-11 11-28 12-25")]
    public void LegalHolidays_AreTheOnesOfPublication15(int year, string days)
    {
        // The 2021 edition was printed before Juneteenth became a holiday.
        var listed = TaxHolidayDates.List(ShippedTaxAgencies.Holidays(), year)
            .Where(day => year != 2021 || day.Month != 6)
            .Select(day => day.ToString("MM-dd", CultureInfo.InvariantCulture));

        Assert.Equal(days.Split(' '), listed);
    }

    [Theory]
    [InlineData("2027-04-30", "2027-05-05")]
    [InlineData("2027-02-09", "2027-02-12")]
    [InlineData("2027-02-12", "2027-02-18")]
    [InlineData("2026-11-24", "2026-11-30")]
    public void SemiweeklyDeposits_HaveThreeBusinessDays(string payDate, string due)
        => Assert.Equal(Day(due), Assert.Single(Federal(DepositSchedules.SemiWeekly, _early, (payDate, 5000))).DueDate);

    [Theory]
    [InlineData("2027-02-26", "2027-03-15")]
    [InlineData("2027-04-30", "2027-05-17")]
    [InlineData("2027-07-30", "2027-08-16")]
    public void MonthlyDeposits_AreDueBythe15th_OrTheNextBusinessDay(string payDate, string due)
        => Assert.Equal(Day(due), Assert.Single(Federal(DepositSchedules.Monthly, _early, (payDate, 5000))).DueDate);

    [Fact]
    public void ASemiweeklyPeriodInTwoQuarters_IsTwoDeposits_DueTheSameDay()
    {
        var deposits = Federal(DepositSchedules.SemiWeekly, _early, ("2027-09-29", 4000), ("2027-10-01", 5000));

        Assert.Equal(
            [(Day("2027-09-29"), Day("2027-09-30"), 4000m, Day("2027-10-06")), (Day("2027-10-01"), Day("2027-10-01"), 5000m, Day("2027-10-06"))],
            deposits.Select(period => (period.PeriodStart, period.PeriodEnd, period.Owed, period.DueDate)));
    }

    [Fact]
    public void ADayOf100000_IsDueTheNextBusinessDay_AndTheDaysAfterStartAgain()
    {
        // Fir Co.: 110,000 on Monday and 30,000 on Tuesday.
        var fir = Federal(DepositSchedules.SemiWeekly, _early, ("2027-03-01", 110_000), ("2027-03-02", 30_000));

        Assert.Equal(
            [(110_000m, Day("2027-03-02"), TaxDueReason.NextDay), (30_000m, Day("2027-03-05"), TaxDueReason.Schedule)],
            fir.Select(period => (period.Owed, period.DueDate, period.Reason)));

        // 95,000 on Tuesday and 10,000 on Wednesday are of two periods, so neither comes to 100,000.
        var two = Federal(DepositSchedules.SemiWeekly, _early, ("2027-03-02", 95_000), ("2027-03-03", 10_000));

        Assert.Equal(
            [(95_000m, Day("2027-03-05"), TaxDueReason.Schedule), (10_000m, Day("2027-03-10"), TaxDueReason.Schedule)],
            two.Select(period => (period.Owed, period.DueDate, period.Reason)));

        Assert.Equal(TaxDueReason.Schedule, Assert.Single(Federal(DepositSchedules.SemiWeekly, _early, ("2027-03-02", 99_999.99m))).Reason);
        Assert.Equal(TaxDueReason.NextDay, Assert.Single(Federal(DepositSchedules.SemiWeekly, _early, ("2027-03-02", 100_000m))).Reason);
    }

    [Fact]
    public void AMonthlyDepositorWith100000_FollowsTheSemiweeklyScheduleFromTheNextDay_ThroughTheNextYear()
    {
        // Elm, Inc. started on 3 May 2027.
        var elm = Federal(DepositSchedules.Monthly, _early, ("2027-05-05", 40_000), ("2027-05-07", 60_000), ("2027-05-12", 20_000), ("2028-12-29", 20_000), ("2029-01-05", 20_000));

        Assert.Equal((100_000m, Day("2027-05-10"), TaxDueReason.NextDay), (elm[0].Owed, elm[0].DueDate, elm[0].Reason));
        Assert.Equal(
            [DepositSchedules.Monthly, DepositSchedules.SemiWeekly, DepositSchedules.SemiWeekly, DepositSchedules.Monthly],
            elm.Select(period => period.Schedule));
        Assert.Equal(Day("2027-05-19"), elm[1].DueDate);
    }

    [Fact]
    public void AQuarterBelow2500_IsPaidWithItsReturn()
    {
        // The quarter is over and came to 2,499.99.
        var small = Federal(DepositSchedules.Monthly, new DateOnly(2027, 4, 2), ("2027-01-15", 1000), ("2027-02-15", 1499.99m));

        Assert.All(small, period => Assert.Equal((Day("2027-04-30"), TaxDueReason.WithReturn), (period.DueDate, period.Reason)));

        // A cent more isn't below it.
        Assert.All(Federal(DepositSchedules.Monthly, new DateOnly(2027, 4, 2), ("2027-01-15", 1000), ("2027-02-15", 1500)), period => Assert.Equal(TaxDueReason.Schedule, period.Reason));

        // The quarter still runs and nothing is known of the one before: the ordinary date.
        Assert.Equal(Day("2027-02-16"), Assert.Single(Federal(DepositSchedules.Monthly, new DateOnly(2027, 2, 1), ("2027-01-15", 1000))).DueDate);

        // The quarter before was below it, so this one may wait too, unless it has a next-day deposit.
        Assert.Equal(TaxDueReason.WithReturn, Federal(DepositSchedules.Monthly, new DateOnly(2027, 2, 1), ("2026-11-15", 1000), ("2027-01-15", 9000))[1].Reason);
        Assert.Equal(TaxDueReason.NextDay, Federal(DepositSchedules.Monthly, new DateOnly(2027, 2, 1), ("2026-11-15", 1000), ("2027-01-15", 100_000))[1].Reason);
    }

    [Fact]
    public void FederalUnemploymentTax_Of500OrLess_IsCarriedToTheNextQuarter()
    {
        // 300 in each of the first quarters: 600 by the end of June, due 2 August as 31 July is a Saturday.
        var carried = Unemployment(new DateOnly(2027, 10, 1), ("2027-02-10", 300), ("2027-05-10", 300), ("2027-08-10", 501));

        Assert.Equal(
            [(Day("2027-08-02"), TaxDueReason.Carried), (Day("2027-08-02"), TaxDueReason.Schedule), (Day("2027-11-01"), TaxDueReason.Schedule)],
            carried.Select(period => (period.DueDate, period.Reason)));

        // Exactly 500 is not more than 500: it waits for the year's return.
        Assert.Equal((Day("2028-01-31"), TaxDueReason.Carried), Unemployment(new DateOnly(2028, 1, 5), ("2027-02-10", 500)).Select(period => (period.DueDate, period.Reason)).Single());
        Assert.Equal(Day("2027-04-30"), Assert.Single(Unemployment(new DateOnly(2027, 4, 5), ("2027-02-10", 500.01m))).DueDate);
    }

    [Theory]
    [InlineData("US-IA", "Monthly", "2027-03-10", 5000, "2027-04-30")]
    [InlineData("US-IA", "Monthly", "2027-04-10", 5000, "2027-05-15")]
    [InlineData("US-KS", "FourTimesMonthly", "2027-03-10", 5000, "2027-03-18")]
    [InlineData("US-ID", "TwiceMonthly", "2027-03-10", 5000, "2027-03-20")]
    [InlineData("US-ID", "TwiceMonthly", "2027-03-20", 5000, "2027-04-05")]
    [InlineData("US-DE", "EighthMonthly", "2027-03-10", 5000, "2027-03-16")]
    [InlineData("US-IN", "EarlyMonthly", "2027-03-10", 5000, "2027-04-20")]
    [InlineData("US-CT", "Weekly", "2027-03-03", 5000, "2027-03-10")]
    [InlineData("US-NJ", "Weekly", "2027-03-03", 5000, "2027-03-10")]
    [InlineData("US-NJ", "Monthly", "2027-04-10", 500, "2027-07-30")]
    [InlineData("US-NJ", "Monthly", "2027-04-10", 500.01, "2027-05-15")]
    [InlineData("US-NY", "WithinFiveDays", "2027-03-05", 699.99, "2027-04-30")]
    [InlineData("US-NY", "WithinFiveDays", "2027-03-05", 700, "2027-03-12")]
    [InlineData("US-NY", "WithinThreeDays", "2027-03-05", 700, "2027-03-10")]
    [InlineData("US-VA", "Monthly", "2027-03-10", 5000, "2027-04-25")]
    [InlineData("US-PA", "Monthly", "2027-12-10", 5000, "2028-01-31")]
    [InlineData("US-MI", "Monthly", "2027-03-10", 5000, "2027-04-15")]
    public void StateDeposits_AreDueWhenTheStateSays(string jurisdiction, string schedule, string payDate, double amount, string due)
    {
        var agency = Agencies().SingleOrDefault(candidate => candidate.Jurisdiction == jurisdiction && candidate.Code is null && candidate.Group == TaxLiabilityGroups.Withholding)
            ?? new TaxAgency { Jurisdiction = jurisdiction };

        Assert.Equal(Day(due), Assert.Single(TaxDepositCalculator.Calculate(_calendar, agency, schedule, [new(Day(payDate), (decimal)amount, 0, "USD")], _early)).DueDate);
    }

    [Fact]
    public void EveryAgency_NamesARegisteredOfficialSource_AndIsListedOnce()
    {
        using var register = JsonDocument.Parse(File.ReadAllText(Path.Combine(ShippedTaxRules.Root(), "tests", "fixtures", "tax", "sources.json")));
        var sources = register.RootElement.GetProperty("sources").EnumerateArray().Select(source => source.GetProperty("id").GetString()).ToHashSet(StringComparer.Ordinal);
        var agencies = Agencies();

        Assert.All(agencies, agency => Assert.True(sources.Contains(agency.Source), agency.Jurisdiction + " " + agency.Source));
        Assert.Equal(agencies.Count, agencies.Select(agency => (agency.Jurisdiction, agency.Code, agency.Group)).Distinct().Count());
        Assert.All(agencies.Where(agency => agency.Code is not null), agency => Assert.NotEmpty(agency.TaxCodes));

        var codes = agencies.SelectMany(agency => agency.TaxCodes).ToList();

        Assert.Equal(codes.Count, codes.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public async Task TheLookback_SuggestsTheScheduleOfTheYear()
    {
        // Rose Co.: 12,000 a quarter from the third quarter of 2024, and 15,000 in the second of 2026.
        var site = new Site { Today = new DateOnly(2027, 1, 4) };
        await using var harness = await site.CreateAsync();
        var quarters = new[] { "2024-07-15", "2024-10-15", "2025-01-15", "2025-04-15", "2025-07-15", "2025-10-15", "2026-01-15" };

        foreach (var day in quarters)
        {
            await site.PayAsync(harness, Day(day), (UnitedStatesTaxCodes.IncomeTax, IncomeTaxCategories.IncomeTax, "US", 12_000));
        }

        await site.PayAsync(harness, Day("2026-04-15"), (UnitedStatesTaxCodes.IncomeTax, IncomeTaxCategories.IncomeTax, "US", 15_000));

        var monthly = Assert.Single(await SuggestAsync(harness, site, 2026));
        var semiweekly = Assert.Single(await SuggestAsync(harness, site, 2027));

        // The first pay is of 15 July 2024, two weeks into the first lookback: pay of those weeks may be missing.
        Assert.Equal((48_000m, DepositSchedules.Monthly, false, true), (monthly.Taxes, monthly.Schedule, monthly.Differs, monthly.MayBeIncomplete));
        Assert.Equal((51_000m, DepositSchedules.SemiWeekly, true, false), (semiweekly.Taxes, semiweekly.Schedule, semiweekly.Differs, semiweekly.MayBeIncomplete));
        Assert.Equal((Day("2025-07-01"), Day("2026-06-30")), (semiweekly.From, semiweekly.To));
    }

    [Fact]
    public async Task AnAgencyOfItsOwn_HasItsOwnRow_AndADepositNamesIt()
    {
        var site = new Site { Today = new DateOnly(2027, 2, 1) };
        await using var harness = await site.CreateAsync();

        await site.PayAsync(
            harness,
            Day("2027-01-15"),
            ("US-CO-SIT", IncomeTaxCategories.IncomeTax, "US-CO", 400),
            ("US-CO-FAMLI-EE", IncomeTaxCategories.SocialInsurance, "US-CO", 88));

        var leave = Assert.Single(await ListAsync(harness, site), period => period.Agency == "US-CO-FAMLI");

        Assert.Equal((88m, Day("2027-04-30")), (leave.Owed, leave.DueDate));

        await harness.RunAsync(async services =>
        {
            var deposits = services.GetRequiredService<ITaxDepositManager>();
            var deposit = await deposits.NewAsync();

            deposit.EmployerId = site.Setup.EmployerId;
            deposit.Jurisdiction = "US-CO";
            deposit.Agency = "US-CO-FAMLI";
            deposit.PeriodStart = leave.PeriodStart;
            deposit.PeriodEnd = leave.PeriodEnd;
            deposit.PaidOn = Day("2027-01-20");
            deposit.Amount = 88;
            await deposits.CreateAsync(deposit);
        });

        var after = await ListAsync(harness, site);

        Assert.Equal(0m, after.Single(period => period.Agency == "US-CO-FAMLI").Balance);
        Assert.Equal((400m, 0m), after.Where(period => period.Agency is null).Select(period => (period.Balance, period.Deposited)).Single());
    }

    [Fact]
    public async Task TheCalendar_HasTheDepositsLeftAndTheFormsNotFiled_AndEachIsToldOnce()
    {
        var site = new Site { Today = new DateOnly(2027, 2, 1) };
        await using var harness = await site.CreateAsync();

        await PayrollTaxFormRecipes.SeedAsync(harness, PayrollTaxFormRecipes.UnitedStates, UnitedStatesTaxForms.Form941);
        await site.PayAsync(harness, Day("2027-01-15"), (UnitedStatesTaxCodes.IncomeTax, IncomeTaxCategories.IncomeTax, "US", 3000));

        var due = await DueAsync(harness, site, "2027-02-01", "2027-06-30");

        // The 15th of February is Washington's Birthday, and Form 941 of the first quarter is due on 30 April.
        Assert.Equal([(Day("2027-02-16"), false), (Day("2027-04-30"), true)], due.Select(item => (item.DueDate, item.IsFiling)));

        // More than five days before: nothing. Then once.
        Assert.Equal(0, await NotifyAsync(harness));
        site.Today = Day("2027-02-11");
        Assert.Equal(1, await NotifyAsync(harness));
        site.Today = Day("2027-02-12");
        Assert.Equal(0, await NotifyAsync(harness));

        var message = Assert.Single(site.Sent);

        Assert.Equal(PayrollConstants.PayrollTaxDueNotificationType, message.Type);
        Assert.StartsWith("~/Admin/payroll/liabilities?employerId=", message.Url, StringComparison.Ordinal);

        // Deposited and filed: the calendar is empty.
        await harness.RunAsync(async services =>
        {
            var deposits = services.GetRequiredService<ITaxDepositManager>();
            var deposit = await deposits.NewAsync();
            var filer = CalendarTestHarness.User("filer", PayrollPermissions.ManagePayrollFilings.Name);
            var filings = services.GetRequiredService<IPayrollFilingService>();

            deposit.EmployerId = site.Setup.EmployerId;
            deposit.Jurisdiction = "US";
            deposit.PeriodStart = Day("2027-01-01");
            deposit.PeriodEnd = Day("2027-01-31");
            deposit.PaidOn = Day("2027-02-12");
            deposit.Amount = 3000;
            await deposits.CreateAsync(deposit);

            var filing = (await filings.PrepareAsync(await site.EmployerAsync(services), UnitedStatesTaxForms.Form941, 2027, 1, filer)).Filing;

            Assert.True((await filings.MarkFiledAsync(filing, Day("2027-02-12"), "CONF-1", filer)).Succeeded);
        });

        Assert.Empty(await DueAsync(harness, site, "2027-02-01", "2027-06-30"));
    }

    [Theory]
    [InlineData(DepositSchedules.Annual, "US-DC-FR900A:2027:0")]
    [InlineData(DepositSchedules.Monthly, "US-DC-FR900Q:2027:1", "US-DC-FR900Q:2027:2", "US-DC-FR900Q:2027:3", "US-DC-FR900Q:2027:4")]
    public async Task TheCalendar_HasTheReturnOfTheEmployersFrequency(string schedule, params string[] expected)
    {
        var site = new Site { Today = new DateOnly(2027, 2, 1) };
        await using var harness = await site.CreateAsync();

        await PayrollTaxFormRecipes.SeedAsync(harness, "payroll-tax-forms-us-dc.recipe.json", "US-DC-FR900Q", "US-DC-FR900A");
        await harness.RunAsync(async services =>
        {
            var employer = await site.EmployerAsync(services);

            employer.Registrations.Add(new EmployerTaxRegistration { Jurisdiction = "US-DC", AccountId = "1", DepositFrequency = schedule, Categories = [IncomeTaxCategories.IncomeTax] });

            // The unemployment account's own frequency says nothing about the withholding return.
            employer.Registrations.Insert(0, new EmployerTaxRegistration { Jurisdiction = "US-DC", AccountId = "2", DepositFrequency = DepositSchedules.Quarterly, Categories = [IncomeTaxCategories.Unemployment] });
            await services.GetRequiredService<IEmployerManager>().UpdateAsync(employer);
        });

        foreach (var day in new[] { "2027-01-15", "2027-04-15", "2027-07-15", "2027-10-15" })
        {
            await site.PayAsync(harness, Day(day), ("US-DC-SIT", IncomeTaxCategories.IncomeTax, "US-DC", 100));
        }

        Assert.Equal(
            expected.Select(form => $"{site.Setup.EmployerId}:{form}"),
            (await DueAsync(harness, site, "2027-02-01", "2028-02-15")).Where(item => item.IsFiling).Select(item => item.Key));
    }

    [Theory]
    [InlineData("sc", "US-SC-WH1605", 3, DepositSchedules.Quarterly, true)]
    [InlineData("sc", "US-SC-WH1605", 4, DepositSchedules.Quarterly, false)]
    [InlineData("mn", "US-MN-Quarter", 1, DepositSchedules.Annual, false)]
    [InlineData("mn", "US-MN-Year", 0, DepositSchedules.Annual, true)]
    [InlineData("va", "US-VA-VA5", 1, DepositSchedules.SemiWeekly, false)]
    [InlineData("va", "US-VA-VA16", 1, DepositSchedules.SemiWeekly, true)]
    [InlineData("va", "US-VA-VA16", 1, DepositSchedules.Monthly, false)]
    [InlineData("va", "US-VA-VA6", 0, DepositSchedules.Monthly, true)]
    public void AStatesReturns_AreForTheEmployersItsDocumentsName(string state, string form, int quarter, string schedule, bool expected)
        => Assert.Equal(expected, new PayrollTaxFormFiling(PayrollTaxFormRecipes.Form($"payroll-tax-forms-us-{state}.recipe.json", form), PayrollTaxFormRecipes.Functions(), new PassThroughStringLocalizer<TaxForm>()).IsFiledFor(quarter, schedule));

    private static IReadOnlyList<TaxLiabilityPeriod> Federal(string schedule, DateOnly today, params (string Day, decimal Amount)[] pay)
        => Calculate(TaxLiabilityGroups.Withholding, schedule, today, pay);

    private static IReadOnlyList<TaxLiabilityPeriod> Unemployment(DateOnly today, params (string Day, decimal Amount)[] pay)
        => Calculate(TaxLiabilityGroups.Unemployment, DepositSchedules.Quarterly, today, pay);

    private static IReadOnlyList<TaxLiabilityPeriod> Calculate(string group, string schedule, DateOnly today, (string Day, decimal Amount)[] pay)
        => TaxDepositCalculator.Calculate(
            _calendar,
            Agencies().Single(agency => agency.Jurisdiction == "US" && agency.Group == group),
            schedule,
            pay.Select(day => new TaxDepositDay(Day(day.Day), day.Amount, 0, "USD")),
            today);

    private static List<TaxAgency> Agencies()
        => ShippedTaxAgencies.List(ShippedTaxAgencies.UnitedStates);

    private static DateOnly Day(string day)
        => DateOnly.ParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static Task<IReadOnlyList<TaxLookbackSuggestion>> SuggestAsync(CalendarTestHarness harness, Site site, int year)
        => harness.RunAsync(services => services.GetRequiredService<ITaxLiabilityService>().SuggestSchedulesAsync(site.Setup.EmployerId, year), commit: false);

    private static Task<IReadOnlyList<TaxLiabilityPeriod>> ListAsync(CalendarTestHarness harness, Site site)
        => harness.RunAsync(services => services.GetRequiredService<ITaxLiabilityService>().ListAsync(site.Setup.EmployerId, Day("2027-01-01"), Day("2027-12-31")), commit: false);

    private static Task<IReadOnlyList<PayrollTaxDue>> DueAsync(CalendarTestHarness harness, Site site, string from, string to)
        => harness.RunAsync(async services => await services.GetRequiredService<IPayrollTaxDueService>().ListAsync(await site.EmployerAsync(services), Day(from), Day(to)), commit: false);

    private static Task<int> NotifyAsync(CalendarTestHarness harness)
        => harness.RunAsync(services => services.GetRequiredService<IPayrollTaxDueNotifier>().NotifyAsync());

    private sealed class Site
    {
        private int _number;

        public DateOnly Today { get; set; }

        public PayRunTests.Setup Setup { get; private set; }

        public List<NotificationMessage> Sent { get; } = [];

        public async Task<CalendarTestHarness> CreateAsync()
        {
            var notifications = new Mock<INotificationService>();
            var users = new Mock<UserManager<IUser>>(Mock.Of<IUserStore<IUser>>(), null, null, null, null, null, null, null, null);

            notifications
                .Setup(service => service.SendAsync(It.IsAny<object>(), It.IsAny<INotificationMessage>(), It.IsAny<CancellationToken>()))
                .Callback((object _, INotificationMessage message, CancellationToken _) => Sent.Add((NotificationMessage)message))
                .ReturnsAsync(new NotificationSendResult { SuccessfulCount = 1 });
            users.Setup(manager => manager.GetUsersInRoleAsync(It.IsAny<string>())).ReturnsAsync([Mock.Of<IUser>()]);
            users.Setup(manager => manager.GetUserIdAsync(It.IsAny<IUser>())).ReturnsAsync("admin");

            var harness = await PayRunTests.CreateHarnessAsync(services =>
            {
                services.AddPayrollFilingsCore().AddTaxFormFunctions<UnitedStatesTaxFormFunctions>();
                services.AddSingleton<ILocalClock>(new FixedOffsetLocalClock(() => Today.ToDateTime(new TimeOnly(9, 0), DateTimeKind.Utc), TimeSpan.Zero));
                services.AddSingleton(notifications.Object);
                services.AddSingleton(users.Object);
                services.AddSingleton<IDocumentManager<PayrollTaxDueNotices>>(new InMemoryDocumentManager<PayrollTaxDueNotices>());
            });

            Setup = await PayRunTests.SetUpAsync(harness);

            return harness;
        }

        public async Task<Employer> EmployerAsync(IServiceProvider services)
            => await services.GetRequiredService<IEmployerManager>().FindByIdAsync(Setup.EmployerId);

        // A paid statement with these taxes withheld.
        public Task PayAsync(CalendarTestHarness harness, DateOnly payDate, params (string Code, string Category, string Jurisdiction, decimal Amount)[] taxes)
            => harness.RunAsync(async services =>
            {
                var number = (++_number).ToString(CultureInfo.InvariantCulture);

                await services.GetRequiredService<PayStatementStore>().CreateAsync(new PayStatement
                {
                    ItemId = "depositstatement" + number.PadLeft(10, '0'),
                    Number = number,
                    EmployerId = Setup.EmployerId,
                    StaffMemberId = Setup.StaffMemberId,
                    ProfileId = (await services.GetRequiredService<IPayProfileManager>().ListByEmployersAsync([Setup.EmployerId])).Single().ItemId,
                    PeriodStart = payDate.AddDays(-19),
                    PeriodEnd = payDate.AddDays(-6),
                    PayDate = payDate,
                    Status = PayStatementStatus.Paid,
                    Currency = "USD",
                    Gross = 100_000,
                    Snapshot = new PayStatementSnapshot { EmployeeName = "Lee Park" },
                    Lines = [.. taxes.Select(tax => new PayStatementLine { Type = PayLineType.Tax, TaxCode = tax.Code, TaxCategory = tax.Category, Jurisdiction = tax.Jurisdiction, Payer = PayLinePayer.Employee, TaxableWages = 1000, Amount = tax.Amount })],
                });
            });
    }
}
