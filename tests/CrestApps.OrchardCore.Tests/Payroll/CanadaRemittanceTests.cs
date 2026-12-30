using CrestApps.Core;
using CrestApps.OrchardCore.Ach.Services;
using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.Payroll.Core.Canada;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Taxation.Core.Canada;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.Taxation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CrestApps.OrchardCore.Tests.Payroll;

/// <summary>
/// The figures of a remittance to the CRA or Revenu Québec, their due dates and the remitter type suggested.
/// </summary>
public sealed class CanadaRemittanceTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ARemittancesFigures_AreWhatThePeriodOwes_AndTheYearsSlipsAddUpToTheRemittances(bool quebec)
    {
        await using var harness = await CreateHarnessAsync();
        var (setup, employer) = await CanadaPayrollFilingsTests.SeedAsync(harness, quebec);
        var filer = CalendarTestHarness.User("filer", PayrollPermissions.ManagePayrollFilings.Name);

        var (periods, statements, t4, rl1) = await harness.RunAsync(async services =>
        {
            var filings = services.GetRequiredService<IPayrollFilingService>();

            return (
                await services.GetRequiredService<ITaxLiabilityService>().ListAsync(setup.EmployerId, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31)),
                await services.GetRequiredService<PayStatementStore>().ListByTaxDayAsync(setup.EmployerId, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31)),
                (await filings.PrepareAsync(employer, CanadaTaxForms.FormT4, 2026, 0, filer)).Filing,
                quebec ? (await filings.PrepareAsync(employer, CanadaTaxForms.FormRl1, 2026, 0, filer)).Filing : null);
        });

        Assert.All(periods, period => Assert.True(CanadaRemittances.Has(period)));

        foreach (var period in periods)
        {
            var remittance = CanadaRemittances.Of(period.Jurisdiction, statements);

            Assert.Equal((period.Owed, period.EmployeeTaxes, period.EmployerTaxes), (remittance.Total, remittance.Lines.Sum(line => line.Employees), remittance.Lines.Sum(line => line.Employer)));
            Assert.Equal((statements.Sum(statement => statement.Gross), 1, new DateOnly(2026, 11, 20)), (remittance.GrossPayroll, remittance.Employees, remittance.LastPayDate));
            Assert.DoesNotContain(remittance.Lines, line => line.Name == CanadaRemittanceLines.Other);
        }

        // The year's slips and summaries owe what the year's remittances are.
        Assert.Equal(t4.Boxes["80"], periods.Where(period => period.Jurisdiction == CanadaTaxAgencies.Federal).Sum(period => period.Owed));
        Assert.Equal(quebec ? [CanadaTaxAgencies.Federal, CanadaTaxAgencies.Quebec] : [CanadaTaxAgencies.Federal], periods.Select(period => period.Jurisdiction).Order(StringComparer.Ordinal));

        if (quebec)
        {
            Assert.Equal(rl1.Boxes["Owed"], periods.Single(period => period.Jurisdiction == CanadaTaxAgencies.Quebec).Owed);
        }
    }

    [Fact]
    public async Task TheYearsSlips_AddUpToTheYearsRemittances_ForPeopleOfThreeProvinces_WithTheShippedRules()
    {
        await using var harness = await CreateHarnessAsync();
        var (setup, employer) = await CanadaPayrollFilingsTests.SeedAsync(harness, quebec: false);
        var provider = ShippedTaxRules.Read("canada-2026").Provider();
        var filer = CalendarTestHarness.User("filer", PayrollPermissions.ManagePayrollFilings.Name);
        var statements = new List<PayStatement>();

        // Twelve monthly pays each, high enough in Quebec for CPP2's and QPP2's part of the year.
        foreach (var (province, income) in new[] { ("CA-ON", 4000m), ("CA-BC", 7400m), ("CA-QC", 8000m) })
        {
            var toDate = new Dictionary<string, IncomeTaxToDate>(StringComparer.Ordinal);

            for (var month = 1; month <= 12; month++)
            {
                var request = new IncomeTaxRequest
                {
                    RegisteredJurisdictions = [CanadaTaxAgencies.Federal, CanadaTaxAgencies.Quebec],
                    WorkJurisdictions = [province],
                    HomeJurisdictions = [province],
                    PayDate = new DateOnly(2026, month, 27),
                    PeriodsPerYear = 12,
                    Currency = "CAD",
                };

                foreach (var category in new[] { IncomeTaxCategories.IncomeTax, IncomeTaxCategories.SocialInsurance, CanadaIncomeTax.Categories.InsurableEarnings })
                {
                    request.Income[category] = income;
                    request.YearIncome[category] = income * (month - 1);
                }

                foreach (var (code, tax) in toDate)
                {
                    request.TaxesToDate[code] = tax;
                }

                var result = await provider.CalculateAsync(request, TestContext.Current.CancellationToken);

                Assert.Empty(result.Problems);

                foreach (var line in result.Lines)
                {
                    var before = toDate.GetValueOrDefault(line.TaxCode) ?? new IncomeTaxToDate();

                    toDate[line.TaxCode] = new IncomeTaxToDate { YearTax = before.YearTax + line.Amount, YearTaxableIncome = before.YearTaxableIncome + line.TaxableIncome };
                }

                statements.Add(new PayStatement
                {
                    ItemId = $"year{province}{month:00}".ToLowerInvariant().PadRight(26, '0'),
                    RunId = setup.RunId,
                    Number = $"{province}-{month}",
                    EmployerId = setup.EmployerId,
                    StaffMemberId = "person" + province,
                    ProfileId = "profile" + province,
                    PeriodStart = new DateOnly(2026, month, 1),
                    PeriodEnd = new DateOnly(2026, month, 25),
                    PayDate = request.PayDate,
                    Status = PayStatementStatus.Paid,
                    Currency = "CAD",
                    Gross = income,
                    Snapshot = new PayStatementSnapshot { EmployeeName = "Person " + province },
                    Lines =
                    [
                        new PayStatementLine { Type = PayLineType.Earning, Amount = income },
                        .. result.Lines.Select(line => new PayStatementLine
                        {
                            Type = PayLineType.Tax,
                            TaxCode = line.TaxCode,
                            TaxCategory = line.Category,
                            Jurisdiction = line.Jurisdiction,
                            RemittedTo = line.CollectedBy == line.Jurisdiction ? null : line.CollectedBy,
                            Payer = line.Payer == IncomeTaxPayer.Employer ? PayLinePayer.Employer : PayLinePayer.Employee,
                            TaxableWages = line.TaxableIncome,
                            Amount = Math.Round(line.Amount, 2, MidpointRounding.AwayFromZero),
                        }),
                    ],
                });
            }
        }

        var (periods, t4, rl1) = await harness.RunAsync(async services =>
        {
            var store = services.GetRequiredService<PayStatementStore>();

            foreach (var statement in statements)
            {
                await store.CreateAsync(statement);
            }

            var filings = services.GetRequiredService<IPayrollFilingService>();

            return (
                await services.GetRequiredService<ITaxLiabilityService>().ListAsync(setup.EmployerId, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31)),
                (await filings.PrepareAsync(employer, CanadaTaxForms.FormT4, 2026, 0, filer)).Filing,
                (await filings.PrepareAsync(employer, CanadaTaxForms.FormRl1, 2026, 0, filer)).Filing);
        });

        // The CPP2 and the QPP2 are part of it.
        Assert.Contains(statements, statement => statement.Lines.Any(line => line.TaxCode == CanadaIncomeTax.TaxCodes.Cpp2 && line.Amount > 0));
        Assert.Contains(statements, statement => statement.Lines.Any(line => line.TaxCode == CanadaIncomeTax.TaxCodes.Qpp2 && line.Amount > 0));

        Assert.Equal(12, periods.Count(period => period.Jurisdiction == CanadaTaxAgencies.Quebec));
        Assert.Equal(t4.Boxes["80"], periods.Where(period => period.Jurisdiction == CanadaTaxAgencies.Federal).Sum(period => period.Owed));
        Assert.Equal(rl1.Boxes["Owed"], periods.Where(period => period.Jurisdiction == CanadaTaxAgencies.Quebec).Sum(period => period.Owed));

        // And so do the figures of each remittance.
        Assert.All(periods, period => Assert.Equal(period.Owed, CanadaRemittances.Of(period.Jurisdiction, statements.Where(statement => statement.PayDate >= period.PeriodStart && statement.PayDate <= period.PeriodEnd)
            .Append(period.PeriodStart.Month == 11 && period.Jurisdiction == CanadaTaxAgencies.Federal ? SeededStatement() : new PayStatement())).Total));

        // The statement the harness starts with, of November 20.
        static PayStatement SeededStatement()
            => new() { Lines = [new PayStatementLine { Type = PayLineType.Tax, Jurisdiction = CanadaTaxAgencies.Federal, Amount = 1676.58m }] };
    }

    [Fact]
    public async Task ADueDate_MovesOnlyWhenTheEmployerSaysSo_PastWeekendsAndTheHolidaysEntered()
    {
        await using var harness = await CreateHarnessAsync();
        var (setup, _) = await CanadaPayrollFilingsTests.SeedAsync(harness, quebec: false);

        async Task<DateOnly> DueAsync(string schedule, CanadaRemittanceRules rules)
            => await harness.RunAsync(async services =>
            {
                var employers = services.GetRequiredService<IEmployerManager>();
                var employer = await employers.FindByIdAsync(setup.EmployerId);

                employer.Registrations.Single(registration => registration.Jurisdiction == CanadaTaxAgencies.Federal).DepositFrequency = schedule;
                employer.Put(new CanadaEmployerSettings { DentalBenefitsCode = 3, Remittances = rules });
                await employers.UpdateAsync(employer);

                return (await services.GetRequiredService<ITaxLiabilityService>().ListAsync(setup.EmployerId, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31))).Single().DueDate;
            });

        // The pay of November 20, twice a month: December 10, a Thursday.
        Assert.Equal(new DateOnly(2026, 12, 10), await DueAsync(DepositSchedules.TwiceMonthly, new()));
        Assert.Equal(new DateOnly(2026, 12, 10), await DueAsync(DepositSchedules.TwiceMonthly, new() { MovesToWorkingDay = false, PublicHolidays = [new DateOnly(2026, 12, 10)] }));
        Assert.Equal(new DateOnly(2026, 12, 14), await DueAsync(DepositSchedules.TwiceMonthly, new() { MovesToWorkingDay = true, PublicHolidays = [new DateOnly(2026, 12, 10), new DateOnly(2026, 12, 11)] }));

        // Four times a month: the third working day after November 21, without the days entered.
        Assert.Equal(new DateOnly(2026, 11, 25), await DueAsync(DepositSchedules.FourTimesMonthly, new()));
        Assert.Equal(new DateOnly(2026, 11, 26), await DueAsync(DepositSchedules.FourTimesMonthly, new() { PublicHolidays = [new DateOnly(2026, 11, 24)] }));
    }

    [Fact]
    public async Task TheRemitterType_FollowsTheAverageMonthOfTwoYearsBefore_OnceItsAmountsAreEntered()
    {
        await using var harness = await CreateHarnessAsync();
        var (setup, _) = await CanadaPayrollFilingsTests.SeedAsync(harness, quebec: false);

        async Task<IReadOnlyList<TaxLookbackSuggestion>> SuggestAsync(CanadaRemittanceRules rules)
            => await harness.RunAsync(async services =>
            {
                var employers = services.GetRequiredService<IEmployerManager>();
                var employer = await employers.FindByIdAsync(setup.EmployerId);

                employer.Put(new CanadaEmployerSettings { DentalBenefitsCode = 3, Remittances = rules });
                await employers.UpdateAsync(employer);

                return await services.GetRequiredService<ITaxLiabilityService>().SuggestSchedulesAsync(setup.EmployerId, 2028);
            });

        // The rule says that the CRA collects Ontario's tax.
        await harness.RunAsync(async services =>
        {
            await services.GetRequiredService<IIncomeTaxRuleManager>().CreateAsync(ShippedTaxRules.Read("canada-2026").Rules.First(rule => rule.TaxCode == "CA-ON-PIT"));
        });

        // The amounts aren't shipped, so nothing is suggested without them.
        Assert.Empty(await SuggestAsync(new()));

        // One month of 2026 had pay, so its taxes are the average: over the monthly amount, up to the twice-monthly one.
        var suggestion = Assert.Single(await SuggestAsync(new() { QuarterlyUpTo = 100, MonthlyUpTo = 1600, TwiceMonthlyUpTo = 1700 }), item => item.Agency.Jurisdiction == CanadaTaxAgencies.Federal);

        Assert.Equal((1676.58m, DepositSchedules.TwiceMonthly, false), (suggestion.Taxes, suggestion.Schedule, suggestion.Differs));
        Assert.Equal(DepositSchedules.FourTimesMonthly, (await SuggestAsync(new() { MonthlyUpTo = 100, TwiceMonthlyUpTo = 1600 })).Single(item => item.Agency.Jurisdiction == CanadaTaxAgencies.Federal).Schedule);
        Assert.Equal(DepositSchedules.QuarterlyMidMonth, (await SuggestAsync(new() { QuarterlyUpTo = 1700, MonthlyUpTo = 1800, TwiceMonthlyUpTo = 1900 })).Single(item => item.Agency.Jurisdiction == CanadaTaxAgencies.Federal).Schedule);
    }

    [Fact]
    public async Task TheAmountsOfTheRemitterTypes_GoUp()
    {
        await using var harness = await CreateHarnessAsync();
        var (_, employer) = await CanadaPayrollFilingsTests.SeedAsync(harness, quebec: false);

        async Task<bool> IsValidAsync(CanadaRemittanceRules rules)
            => await harness.RunAsync(async services =>
            {
                employer.Put(new CanadaEmployerSettings { DentalBenefitsCode = 3, Remittances = rules });

                return (await services.GetRequiredService<IEmployerManager>().ValidateAsync(employer)).Succeeded;
            }, commit: false);

        Assert.True(await IsValidAsync(new()));
        Assert.True(await IsValidAsync(new() { MonthlyUpTo = 10, TwiceMonthlyUpTo = 20 }));
        Assert.False(await IsValidAsync(new() { MonthlyUpTo = 20, TwiceMonthlyUpTo = 10 }));
        Assert.False(await IsValidAsync(new() { MonthlyUpTo = 20 }));
        Assert.False(await IsValidAsync(new() { QuarterlyUpTo = 5 }));
        Assert.False(await IsValidAsync(new() { QuarterlyUpTo = 15, MonthlyUpTo = 10, TwiceMonthlyUpTo = 20 }));
    }

    [Fact]
    public void ALevy_IsOwedToItsOwnAgency_WithNoDueDateUntilItsScheduleIsEntered()
    {
        var provider = new CanadaTaxAgencies();
        var agencies = provider.List();
        var employer = new Employer { Registrations = [new EmployerTaxRegistration { Jurisdiction = "CA-ON", Agency = CanadaLevies.Ontario, DepositFrequency = DepositSchedules.Monthly }] };

        provider.Configure(employer, agencies);

        Assert.Equal(CanadaLevies.TaxCodes.Order(StringComparer.Ordinal), agencies.Where(agency => agency.Code is not null).SelectMany(agency => agency.TaxCodes).Order(StringComparer.Ordinal));
        Assert.All(agencies.Where(agency => agency.Code is not null), agency => Assert.Equal(agency.Code != CanadaLevies.Ontario, agency.NoDueDate));

        // The next employer's own settings replace them.
        provider.Configure(new Employer(), agencies);
        Assert.All(agencies.Where(agency => agency.Code is not null), agency => Assert.True(agency.NoDueDate));

        // Every employer's agencies are new ones, so two sites never share a rule.
        Assert.DoesNotContain(provider.List()[0], agencies);
        Assert.True(new TaxDepositCalendar(new FederalReserveBankingCalendar()).IsWorkingDay(agencies[0], new DateOnly(2026, 7, 1)));
    }

    private static Task<CalendarTestHarness> CreateHarnessAsync()
        => CanadaPayrollFilingsTests.CreateHarnessAsync(services =>
        {
            services.TryAddEnumerable(ServiceDescriptor.Singleton<ITaxAgencyProvider, CanadaTaxAgencies>());
            services.TryAddEnumerable(ServiceDescriptor.Singleton<IEmployerTaxAgencyConfigurator, CanadaTaxAgencies>());
        });
}
