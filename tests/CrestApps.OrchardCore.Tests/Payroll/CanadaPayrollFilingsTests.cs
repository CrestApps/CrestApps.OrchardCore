using System.Text.Json.Serialization;
using System.Xml.Linq;
using CrestApps.Core;
using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.Payroll.Core;
using CrestApps.OrchardCore.Payroll.Core.Calculation;
using CrestApps.OrchardCore.Payroll.Core.Canada;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Core.TaxForms;
using CrestApps.OrchardCore.Payroll.DataSources;
using CrestApps.OrchardCore.Payroll.Migrations;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Taxation.Core.Canada;
using CrestApps.OrchardCore.Taxation.Core.TaxForms;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.Taxation;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.DataSources;
using OrchardCore.DataSources.Files;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Tests.Payroll;

/// <summary>
/// Canada Payroll Filings: T4 and RL-1 slips and summaries from the statements, source deductions remitted to the agency
/// that collects them on the employer's remitter schedule, and the T4 XML file.
/// </summary>
public sealed class CanadaPayrollFilingsTests
{
    [Fact]
    public async Task T4_IsWorkedOutFromTheStatements_AndProvincialTaxIsRemittedToTheCraWithTheRest()
    {
        await using var harness = await CreateHarnessAsync();
        var (setup, employer) = await SeedAsync(harness, quebec: false);
        var filer = CalendarTestHarness.User("filer", PayrollPermissions.ManagePayrollFilings.Name);

        var (t4, liabilities) = await harness.RunAsync(async services =>
        {
            var deposits = services.GetRequiredService<ITaxDepositManager>();
            var deposit = await deposits.NewAsync();

            deposit.EmployerId = setup.EmployerId;
            deposit.Jurisdiction = "CA";
            deposit.PeriodStart = new DateOnly(2026, 11, 16);
            deposit.PeriodEnd = new DateOnly(2026, 11, 30);
            deposit.Amount = 600;
            deposit.PaidOn = new DateOnly(2026, 12, 10);
            await deposits.CreateAsync(deposit);

            return (
                (await services.GetRequiredService<IPayrollFilingService>().PrepareAsync(employer, CanadaTaxForms.FormT4, 2026, 0, filer)).Filing,
                await services.GetRequiredService<ITaxLiabilityService>().ListAsync(setup.EmployerId, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31)));
        });

        // Box 14 the wages, 16 CPP, 18 EI, 22 federal and Ontario tax together, 24 and 26 the bases.
        var lee = Assert.Single(t4.People);

        Assert.Equal((5000m, 290.49m, 81.50m, 900m, 5000m, 5000m), (lee.Boxes["14"], lee.Boxes["16"], lee.Boxes["18"], lee.Boxes["22"], lee.Boxes["24"], lee.Boxes["26"]));
        Assert.Equal("6789", lee.TaxIdHint);

        // Box 10, stored with the slip: the province of the statements' provincial tax.
        Assert.Equal("CA-ON", lee.Jurisdiction);

        // The Summary: the employer's CPP and EI (1.4 times), total deductions, the remittance and the balance.
        Assert.Equal((290.49m, 114.10m, 1676.58m, 600m, 1076.58m, 1m), (t4.Boxes["27"], t4.Boxes["19"], t4.Boxes["80"], t4.Boxes["82"], t4.Boxes["86"], t4.Boxes["88"]));
        Assert.Empty(t4.Notes);

        // One CRA period for everything, Ontario's tax included, twice a month: the 16th to the 30th due 10 December.
        var period = Assert.Single(liabilities);

        Assert.Equal(("CA", TaxLiabilityGroups.Withholding, DepositSchedules.TwiceMonthly), (period.Jurisdiction, period.Group, period.Schedule));
        Assert.Equal((new DateOnly(2026, 11, 16), new DateOnly(2026, 11, 30), new DateOnly(2026, 12, 10)), (period.PeriodStart, period.PeriodEnd, period.DueDate));
        Assert.Equal((1676.58m, 600m, 1076.58m), (period.Owed, period.Deposited, period.Balance));
    }

    [Fact]
    public async Task Rl1_AndT4_ForAQuebecEmployee_AndRevenuQuebecIsOwedItsOwnDeductions()
    {
        await using var harness = await CreateHarnessAsync();
        var (setup, employer) = await SeedAsync(harness, quebec: true);
        var filer = CalendarTestHarness.User("filer", PayrollPermissions.ManagePayrollFilings.Name);

        var (rl1, t4, liabilities) = await harness.RunAsync(async services =>
        {
            var filings = services.GetRequiredService<IPayrollFilingService>();

            return (
                (await filings.PrepareAsync(employer, CanadaTaxForms.FormRl1, 2026, 0, filer)).Filing,
                (await filings.PrepareAsync(employer, CanadaTaxForms.FormT4, 2026, 0, filer)).Filing,
                await services.GetRequiredService<ITaxLiabilityService>().ListAsync(setup.EmployerId, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31)));
        });

        var slip = Assert.Single(rl1.People);

        Assert.Equal((5000m, 298.04m, 65.00m, 500m, 5000m, 21.50m, 5000m), (slip.Boxes["A"], slip.Boxes["B.A"], slip.Boxes["C"], slip.Boxes["E"], slip.Boxes["G"], slip.Boxes["H"], slip.Boxes["I"]));
        Assert.Equal((298.04m, 30.10m), (rl1.Boxes["QPP.Employer"], rl1.Boxes["QPIP.Employer"]));

        // The employer's health services fund contribution is on the RL-1 Summary and owed to Revenu Québec.
        Assert.Equal((82.50m, 500m + 298.04m + 21.50m + 298.04m + 30.10m + 82.50m), (rl1.Boxes["HSF"], rl1.Boxes["Owed"]));

        // The T4 has the QPP in box 17 and the federal tax only (never Quebec's) in box 22.
        var t4Slip = Assert.Single(t4.People);

        Assert.Equal((298.04m, 0m, 65.00m, 400m, 21.50m), (t4Slip.Boxes["17"], t4Slip.Boxes["16"], t4Slip.Boxes["18"], t4Slip.Boxes["22"], t4Slip.Boxes["55"]));

        // The CRA is owed the federal tax and EI; Revenu Québec its tax, QPP and QPIP, monthly.
        var cra = Assert.Single(liabilities, item => item.Jurisdiction == "CA");
        var quebec = Assert.Single(liabilities, item => item.Jurisdiction == "CA-QC");

        Assert.Equal(400m + 65.00m + 91.00m, cra.Owed);
        Assert.Equal((500m + 298.04m + 298.04m + 21.50m + 30.10m + 82.50m, new DateOnly(2026, 12, 15)), (quebec.Owed, quebec.DueDate));
    }

    [Theory]
    [InlineData(DepositSchedules.QuarterlyMidMonth, "2026-11-20", "2026-10-01", "2026-12-31", "2027-01-15")]
    [InlineData(DepositSchedules.TwiceMonthly, "2026-11-06", "2026-11-01", "2026-11-15", "2026-11-25")]
    [InlineData(DepositSchedules.TwiceMonthly, "2026-11-20", "2026-11-16", "2026-11-30", "2026-12-10")]
    [InlineData(DepositSchedules.FourTimesMonthly, "2026-11-06", "2026-11-01", "2026-11-07", "2026-11-11")]
    [InlineData(DepositSchedules.FourTimesMonthly, "2026-11-27", "2026-11-22", "2026-11-30", "2026-12-03")]
    public void RemitterSchedules_GiveThePeriodAndItsDueDate(string schedule, string payDate, string start, string end, string due)
    {
        var (first, last, dueDate) = TaxLiabilityService.Period(schedule, DateOnly.Parse(payDate, System.Globalization.CultureInfo.InvariantCulture));

        Assert.Equal((DateOnly.Parse(start, System.Globalization.CultureInfo.InvariantCulture), DateOnly.Parse(end, System.Globalization.CultureInfo.InvariantCulture), DateOnly.Parse(due, System.Globalization.CultureInfo.InvariantCulture)), (first, last, dueDate));
    }

    [Fact]
    public async Task TheTaxesStep_KeepsWhichAgencyATaxIsRemittedTo()
    {
        var provider = new FixedProvider(new IncomeTaxLine { TaxCode = "CA-ON-PIT", Name = "Ontario income tax", Jurisdiction = "CA-ON", CollectedBy = "CA", Category = IncomeTaxCategories.IncomeTax, TaxableIncome = 1000, Amount = 50 },
            new IncomeTaxLine { TaxCode = "CA-QC-PIT", Name = "Quebec income tax", Jurisdiction = "CA-QC", CollectedBy = "CA-QC", Category = IncomeTaxCategories.IncomeTax, TaxableIncome = 1000, Amount = 60 });
        var step = new TaxesPayCalculationStep([provider], Options.Create(new IncomeTaxCategoryOptions()), new ServiceCollection().BuildServiceProvider(), new CrestApps.OrchardCore.Tests.Telephony.Doubles.PassThroughStringLocalizer<TaxesPayCalculationStep>());
        var context = new PayCalculationContext { Profile = new EmployeePayProfile(), PayDate = new DateOnly(2026, 11, 20) };

        await step.ExecuteAsync(context, TestContext.Current.CancellationToken);

        Assert.Equal([("CA-ON", "CA"), ("CA-QC", null)], context.Lines.Select(line => (line.Jurisdiction, line.RemittedTo)));
    }

    [Fact]
    public async Task T4_HasASlipForEachProvinceOfEmployment_AndNotesAMissingDentalBenefitsCode()
    {
        await using var harness = await CreateHarnessAsync();
        var (setup, employer) = await SeedAsync(harness, quebec: false);
        var filer = CalendarTestHarness.User("filer", PayrollPermissions.ManagePayrollFilings.Name);

        var t4 = await harness.RunAsync(async services =>
        {
            var regular = await services.GetRequiredService<IPayCodeManager>().FindByCodeAsync("REG");
            var profile = (await services.GetRequiredService<IPayProfileManager>().ListByEmployersAsync([setup.EmployerId])).Single();

            // Lee moves to British Columbia in December: a second slip, box 10 BC.
            await services.GetRequiredService<PayStatementStore>().CreateAsync(new PayStatement
            {
                ItemId = "castatement000000000000002",
                RunId = setup.RunId,
                Number = "2",
                EmployerId = setup.EmployerId,
                StaffMemberId = setup.StaffMemberId,
                ProfileId = profile.ItemId,
                PeriodStart = new DateOnly(2026, 11, 29),
                PeriodEnd = new DateOnly(2026, 12, 12),
                PayDate = new DateOnly(2026, 12, 18),
                Status = PayStatementStatus.Paid,
                Currency = "CAD",
                Gross = 3000,
                Snapshot = new PayStatementSnapshot { EmployeeName = "Lee Park" },
                Lines =
                [
                    new PayStatementLine { Type = PayLineType.Earning, PayCodeId = regular.ItemId, Amount = 3000 },
                    new PayStatementLine { Type = PayLineType.Tax, TaxCode = CanadaIncomeTax.TaxCodes.FederalIncomeTax, TaxCategory = IncomeTaxCategories.IncomeTax, Jurisdiction = "CA", Payer = PayLinePayer.Employee, TaxableWages = 3000, Amount = 340 },
                    new PayStatementLine { Type = PayLineType.Tax, TaxCode = "CA-BC-PIT", TaxCategory = IncomeTaxCategories.IncomeTax, Jurisdiction = "CA-BC", RemittedTo = "CA", Payer = PayLinePayer.Employee, TaxableWages = 3000, Amount = 140 },
                    new PayStatementLine { Type = PayLineType.Tax, TaxCode = CanadaIncomeTax.TaxCodes.Cpp, TaxCategory = IncomeTaxCategories.SocialInsurance, Jurisdiction = "CA", Payer = PayLinePayer.Employee, TaxableWages = 3000, Amount = 170.49m },
                    new PayStatementLine { Type = PayLineType.Tax, TaxCode = CanadaIncomeTax.TaxCodes.EmploymentInsurance, TaxCategory = CanadaIncomeTax.Categories.InsurableEarnings, Jurisdiction = "CA", Payer = PayLinePayer.Employee, TaxableWages = 3000, Amount = 48.90m },
                ],
            });

            employer.Put(new CanadaEmployerSettings());

            return (await services.GetRequiredService<IPayrollFilingService>().PrepareAsync(employer, CanadaTaxForms.FormT4, 2026, 0, filer)).Filing;
        });

        Assert.Equal([("CA-ON", 5000m, 900m), ("CA-BC", 3000m, 480m)], t4.People.Select(person => (person.Jurisdiction, person.Boxes["14"], person.Boxes["22"])));
        Assert.Equal((8000m, 2m), (t4.Boxes["14"], t4.Boxes["88"]));
        Assert.Contains(t4.Notes, note => note.Contains("box 45", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AnEmployersDentalBenefitsCode_IsOneOfTheFive_ForARecipeAndTheEditorAlike()
    {
        await using var harness = await CreateHarnessAsync();
        var (_, employer) = await SeedAsync(harness, quebec: false);

        var (bad, good) = await harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IEmployerManager>();

            employer.Put(new CanadaEmployerSettings { DentalBenefitsCode = 6 });

            var refused = await manager.ValidateAsync(employer);

            employer.Put(new CanadaEmployerSettings { DentalBenefitsCode = 5 });

            return (refused, await manager.ValidateAsync(employer));
        }, commit: false);

        Assert.Contains(bad.Errors, error => error.MemberNames.Contains(nameof(CanadaEmployerSettings.DentalBenefitsCode)));
        Assert.True(good.Succeeded, string.Join(" ", good.Errors.Select(error => error.ErrorMessage)));
    }

    [Fact]
    public void ByProvinceOfEmployment_PutsAStatementWithNoProvinceWithTheOneBefore()
    {
        static PayStatement Statement(int day, string province)
            => new()
            {
                PayDate = new DateOnly(2026, 3, day),
                Lines = province is null ? [] : [new PayStatementLine { Type = PayLineType.Tax, TaxCode = province + "-PIT", Jurisdiction = province, Amount = 1 }],
            };

        var groups = PayrollFilingSums.ByJurisdictionUnder([Statement(20, "CA-AB"), Statement(6, null), Statement(13, "CA-ON"), Statement(27, null)], "CA");

        // The first statement has none before it: the first province after it.
        Assert.Equal([("CA-ON", 2), ("CA-AB", 2)], groups.Select(group => (group.Jurisdiction, group.Statements.Count)));
    }

    [Fact]
    public void TheTaxProvider_IsTheOneNamed_ElseTheOnlyOne_ElseTheOnlyOneBesidesTheBuiltInRules()
    {
        var builtIn = new NamedProvider(CrestApps.OrchardCore.Taxation.Core.Services.IncomeTaxRulesProvider.ProviderName);
        var engine = new NamedProvider("Engine");
        var other = new NamedProvider("Other");

        Assert.Same(builtIn, TaxesPayCalculationStep.ChooseProvider([builtIn], null));
        Assert.Same(engine, TaxesPayCalculationStep.ChooseProvider([builtIn, engine], null));
        Assert.Same(builtIn, TaxesPayCalculationStep.ChooseProvider([builtIn, engine], builtIn.Name));
        Assert.Null(TaxesPayCalculationStep.ChooseProvider([builtIn, engine, other], null));
        Assert.Null(TaxesPayCalculationStep.ChooseProvider([builtIn, engine], "Gone"));
    }

    [Fact]
    public void TheTaxRequest_CarriesTheEmployersRegistrations_AndItsValuesOnThePayDate()
    {
        var employer = new Employer
        {
            Registrations =
            [
                new EmployerTaxRegistration { Jurisdiction = "CA-QC", AccountId = "1234567890TQ0001" },
                new EmployerTaxRegistration { Jurisdiction = "CA", AccountId = "123456789RP0001" },
            ],
            TaxValues =
            [
                new EmployerTaxValue { TaxCode = "CA-QC-HSF", Rates = [new DatedRate { EffectiveFrom = new DateOnly(2026, 1, 1), Rate = 2.31m }, new DatedRate { EffectiveFrom = new DateOnly(2026, 12, 1), Rate = 2.5m }] },
                new EmployerTaxValue { TaxCode = "CA-EI-ER", Rates = [new DatedRate { EffectiveFrom = new DateOnly(2027, 1, 1), Rate = 1.2m }] },
            ],
        };
        var step = new TaxesPayCalculationStep([], Options.Create(new IncomeTaxCategoryOptions()), new ServiceCollection().BuildServiceProvider(), new CrestApps.OrchardCore.Tests.Telephony.Doubles.PassThroughStringLocalizer<TaxesPayCalculationStep>());
        var request = step.Request(new PayCalculationContext { Employer = employer, PayDate = new DateOnly(2026, 11, 20) });

        Assert.Equal([("CA-QC", "1234567890TQ0001"), ("CA", "123456789RP0001")], request.Registrations.Select(registration => (registration.Jurisdiction, registration.AccountId)));

        // The value in effect on the pay date; a value that starts later isn't sent.
        Assert.Equal([("CA-QC-HSF", 2.31m)], request.PayerValues.Select(value => (value.TaxCode, value.Value)));
    }

    [Fact]
    public async Task ACanadianEmployee_NeedsExactlyOneProvinceOfEmployment_FromTheWorkSite()
    {
        var canadian = new Employer { ItemId = "ca", Registrations = [new EmployerTaxRegistration { Jurisdiction = "CA" }] };
        var american = new Employer { ItemId = "us", Registrations = [new EmployerTaxRegistration { Jurisdiction = "US" }] };
        var employers = new Moq.Mock<IEmployerManager>();

        employers.Setup(manager => manager.FindByIdAsync("ca", Moq.It.IsAny<CancellationToken>())).Returns(new ValueTask<Employer>(canadian));
        employers.Setup(manager => manager.FindByIdAsync("us", Moq.It.IsAny<CancellationToken>())).Returns(new ValueTask<Employer>(american));

        var sites = new Dictionary<string, string[]> { ["toronto"] = ["CA-ON"], ["border"] = ["CA-ON", "CA-QC"], ["nowhere"] = [] };
        var teams = new Moq.Mock<CrestApps.OrchardCore.Teams.Services.ITeamManager>();

        teams.Setup(manager => manager.FindByIdAsync(Moq.It.IsAny<string>(), Moq.It.IsAny<CancellationToken>()))
            .Returns((string id, CancellationToken _) =>
            {
                var team = new CrestApps.OrchardCore.Teams.Models.Team { ItemId = id };

                team.Put(new PayrollTeamSettings { Jurisdictions = [.. sites[id]] });

                return new ValueTask<CrestApps.OrchardCore.Teams.Models.Team>(team);
            });

        var services = new ServiceCollection().AddSingleton(new PayrollTeamsFeature()).AddSingleton(teams.Object).BuildServiceProvider();
        var provider = new CanadaProvinceOfEmploymentBlockers(employers.Object, services, new CrestApps.OrchardCore.Tests.Telephony.Doubles.PassThroughStringLocalizer<CanadaProvinceOfEmploymentBlockers>());

        async Task<string[]> BlockersAsync(string employerId, string siteId, PayWorkerType type = PayWorkerType.Employee)
        {
            var blockers = new List<PayBlocker>();

            await provider.AddBlockersAsync(new EmployeePayProfile { EmployerId = employerId, WorkSiteTeamId = siteId, WorkerType = type, HomeAddress = new() { Country = "CA", Region = "ON" } }, blockers, TestContext.Current.CancellationToken);

            return [.. blockers.Select(blocker => blocker.Code)];
        }

        Assert.Empty(await BlockersAsync("ca", "toronto"));

        // Where they live is no province of employment.
        Assert.Equal([CanadaProvinceOfEmploymentBlockers.NoProvinceCode], await BlockersAsync("ca", null));
        Assert.Equal([CanadaProvinceOfEmploymentBlockers.NoProvinceCode], await BlockersAsync("ca", "nowhere"));
        Assert.Equal([CanadaProvinceOfEmploymentBlockers.SeveralProvincesCode], await BlockersAsync("ca", "border"));

        // A contractor, or an employer not registered with the CRA, needs none.
        Assert.Empty(await BlockersAsync("ca", null, PayWorkerType.Contractor));
        Assert.Empty(await BlockersAsync("us", null));
    }

    [Fact]
    public async Task AYearWithNoMaximumsOfItsOwn_IsNoted_AndFiledOnlyOnceConfirmed()
    {
        await using var harness = await CreateHarnessAsync();
        var (_, employer) = await SeedAsync(harness, quebec: false);
        var filer = CalendarTestHarness.User("filer", PayrollPermissions.ManagePayrollFilings.Name);

        var (known, unknown, refused, confirmed) = await harness.RunAsync(async services =>
        {
            var service = services.GetRequiredService<IPayrollFilingService>();
            var filing = (await service.PrepareAsync(employer, CanadaTaxForms.FormT4, 2028, 0, filer)).Filing;

            return (
                (await service.PrepareAsync(employer, CanadaTaxForms.FormT4, 2027, 0, filer)).Filing,
                filing,
                await service.MarkFiledAsync(filing, new DateOnly(2029, 2, 10), null, filer),
                await service.MarkFiledAsync(filing, new DateOnly(2029, 2, 10), null, filer, oldValuesConfirmed: true));
        });

        // 2028 uses the maximums of 2027 and says so; 2027 has its own.
        Assert.Empty(known.OldValues);
        Assert.Equal([("MaximumInsurableEarnings", 2027), ("MaximumParentalInsurableEarnings", 2027), ("MaximumPensionableEarnings", 2027)], unknown.OldValues.Select(value => (value.Name, value.Year)));
        Assert.Equal(3, unknown.Notes.Count(note => note.Contains("the figure of 2027", StringComparison.Ordinal)));
        Assert.Contains("MaximumInsurableEarnings (2027)", Assert.Single(refused.Errors), StringComparison.Ordinal);
        Assert.True(confirmed.Succeeded);
        Assert.Equal(PayrollFilingStatus.Filed, unknown.Status);
    }

    [Fact]
    public void TheSlips_ReportIncomeBeforeDeductions_AndTheDeductionsInTheirOwnBoxes()
    {
        var regular = PayCodeOf("reg", PayCodeClass.Earning, PayCodeTaxTreatment.Taxed);
        var benefit = PayCodeOf("benefit", PayCodeClass.ImputedIncome, PayCodeTaxTreatment.Taxed, "CA-T4:40", "CA-RL1:L");
        var pension = PayCodeOf("rpp", PayCodeClass.Deduction, PayCodeTaxTreatment.Exempt, "CA-T4:20", "CA-RL1:D");
        var dues = PayCodeOf("dues", PayCodeClass.Deduction, PayCodeTaxTreatment.Exempt, "CA-T4:44", "CA-RL1:F");
        var codes = new[] { regular, benefit, pension, dues }.ToDictionary(code => code.ItemId, StringComparer.Ordinal);
        PayStatement[] statements =
        [
            new()
            {
                PayDate = new DateOnly(2026, 3, 13),
                Lines =
                [
                    new PayStatementLine { Type = PayLineType.Earning, PayCodeId = "reg", Amount = 5000 },
                    new PayStatementLine { Type = PayLineType.ImputedIncome, PayCodeId = "benefit", Amount = 100 },
                    new PayStatementLine { Type = PayLineType.Deduction, PayCodeId = "rpp", Amount = 300 },
                    new PayStatementLine { Type = PayLineType.Deduction, PayCodeId = "dues", Amount = 50 },
                    new PayStatementLine { Type = PayLineType.Tax, TaxCode = CanadaIncomeTax.TaxCodes.Qpp, Jurisdiction = "CA-QC", TaxableWages = 5100, Amount = 300 },
                ],
            },
        ];

        // RC4120: box 14 is the income before deductions; the pension and the dues are in boxes 20 and 44.
        var t4 = PayrollTaxFormRecipes.PersonFields(PayrollTaxFormRecipes.Form(PayrollTaxFormRecipes.Canada, CanadaTaxForms.FormT4), statements, codes, 2026);

        Assert.Equal((5100m, 300m, 50m, 100m), (t4["14"], t4["20"], t4["44"], t4["40"]));

        var rl1 = PayrollTaxFormRecipes.PersonFields(PayrollTaxFormRecipes.Form(PayrollTaxFormRecipes.Canada, CanadaTaxForms.FormRl1), statements, codes, 2026);

        Assert.Equal((5100m, 300m, 50m, 100m), (rl1["A"], rl1["D"], rl1["F"], rl1["L"]));
    }

    [Fact]
    public void Box26_LeavesOutTheMonthsNoCppIsOwed()
    {
        // Someone who turned 18 in June: the pays before July have no CPP line.
        var regular = PayCodeOf("reg", PayCodeClass.Earning, PayCodeTaxTreatment.Taxed);
        var rules = ShippedTaxRules.Read("canada-2026").Rules;
        var statements = Enumerable.Range(1, 12).Select(month =>
        {
            var statement = new PayStatement { ItemId = "s" + month, StaffMemberId = "lee", ProfileId = "lee", PayDate = new DateOnly(2026, month, 15), Lines = [new PayStatementLine { Type = PayLineType.Earning, PayCodeId = "reg", Amount = 1000 }] };

            statement.Lines.Add(new PayStatementLine { Type = PayLineType.Tax, TaxCode = CanadaIncomeTax.TaxCodes.FederalIncomeTax, Jurisdiction = "CA", TaxableWages = 1000, Amount = 10 });
            statement.Lines.Add(new PayStatementLine { Type = PayLineType.Tax, TaxCode = "CA-ON-PIT", Jurisdiction = "CA-ON", TaxableWages = 1000, Amount = 5 });

            if (month > 6)
            {
                statement.Lines.Add(new PayStatementLine { Type = PayLineType.Tax, TaxCode = CanadaIncomeTax.TaxCodes.Cpp, Jurisdiction = "CA", TaxableWages = 1000, Amount = 42.15m });
            }

            return statement;
        }).ToList();
        var filing = PayrollTaxFormRecipes.Prepare(PayrollTaxFormRecipes.Form(PayrollTaxFormRecipes.Canada, CanadaTaxForms.FormT4), statements, new Dictionary<string, PayCode> { ["reg"] = regular }, 2026, rules: [.. rules.Where(rule => rule.AppliesOn(new DateOnly(2026, 12, 31)))]);

        Assert.Equal((12000m, 6000m), (filing.Boxes["14"], filing.Boxes["26"]));
    }

    [Fact]
    public void QuebecsEarnings_StayWithinTheYearsMaximums()
    {
        PayStatement[] statements =
        [
            new()
            {
                PayDate = new DateOnly(2026, 3, 13),
                Lines =
                [
                    new PayStatementLine { Type = PayLineType.Tax, TaxCode = CanadaIncomeTax.TaxCodes.Qpp, Jurisdiction = "CA-QC", TaxableWages = 120000, Amount = 4479.30m },
                    new PayStatementLine { Type = PayLineType.Tax, TaxCode = CanadaIncomeTax.TaxCodes.Qpip, Jurisdiction = "CA-QC", TaxableWages = 120000, Amount = 442.90m },
                ],
            },
        ];
        var codes = new Dictionary<string, PayCode>();
        var rl1 = PayrollTaxFormRecipes.PersonFields(PayrollTaxFormRecipes.Form(PayrollTaxFormRecipes.Canada, CanadaTaxForms.FormRl1), statements, codes, 2026);
        var t4 = PayrollTaxFormRecipes.PersonFields(PayrollTaxFormRecipes.Form(PayrollTaxFormRecipes.Canada, CanadaTaxForms.FormT4), statements, codes, 2026);

        // The QPIP's maximum is the yearly premium over its rate: 442.90 at 0.43%.
        Assert.Equal((85000m, 103000m, 103000m), (rl1["G"], rl1["I"], t4["56"]));
    }

    [Fact]
    public void TheUpgrade_ReplacesOnlyFormulasThatChanged_AndAddsBoxesTheRecipeHas()
    {
        Assert.All(CanadaTaxFormsMigrations.Version4, upgrade =>
        {
            var form = PayrollTaxFormRecipes.Form(PayrollTaxFormRecipes.Canada, upgrade.Form);

            Assert.All(upgrade.Fields, number => Assert.Contains(form.Fields, field => field.Number == number && field.AcceptsReportedAmounts));
            Assert.All(upgrade.Formulas, formula => Assert.NotEqual(formula.Value, form.Fields.Single(field => field.Number == formula.Key).Formula));
            Assert.All(upgrade.Values, name => Assert.Contains(form.Values, value => value.Name == name));
        });
    }

    [Fact]
    public void T4Xml_WritesTheOtherAmounts_InTheOrderOfTheSpecification()
    {
        var employer = new T4XmlEmployer("123456789RP0001", "Contoso", null, null, "QC", "CAN", null, "Pat Lee", "4165550100", "pat@example.com");
        var slip = new T4XmlSlip("046454286", "Lee", "Park", null, null, "QC", "CAN", null, "QC", null, new Dictionary<string, decimal>(StringComparer.Ordinal) { ["14"] = 5100, ["20"] = 300, ["24"] = 5100, ["26"] = 5100, ["40"] = 100, ["44"] = 50, ["52"] = 600.4m, ["56"] = 5100 }, 3, PensionPlanNumber: "1234567");
        var xml = XDocument.Parse(CanadaT4Xml.Write(employer, [slip], 2026, new Dictionary<string, decimal>()));
        var written = xml.Descendants("T4Slip").Single();

        Assert.Equal(["EMPE_NM", "EMPE_ADDR", "sin", "bn", "rpp_dpsp_rgst_nbr", "cpp_qpp_xmpt_cd", "ei_xmpt_cd", "prov_pip_xmpt_cd", "rpt_tcd", "empt_prov_cd", "empr_dntl_ben_rpt_cd", "T4_AMT", "OTH_INFO"], written.Elements().Select(element => element.Name.LocalName));
        Assert.Equal(["empt_incamt", "rpp_cntrb_amt", "ei_insu_ern_amt", "cpp_qpp_ern_amt", "unn_dues_amt", "padj_amt", "prov_insu_ern_amt"], written.Element("T4_AMT")!.Elements().Select(element => element.Name.LocalName));
        Assert.Equal(("600.00", "100.00", "0"), (written.Element("T4_AMT")!.Element("padj_amt")!.Value, written.Element("OTH_INFO")!.Element("oth_tx_ben_amt")!.Value, written.Element("cpp_qpp_xmpt_cd")!.Value));
        Assert.Equal(("300.00", "600.00"), (xml.Descendants("tot_rpp_cntrb_amt").Single().Value, xml.Descendants("tot_padj_amt").Single().Value));
    }

    private static PayCode PayCodeOf(string id, PayCodeClass type, PayCodeTaxTreatment treatment, params string[] boxes)
    {
        var code = new PayCode { ItemId = id, Code = id, Class = type, Kind = PayCodeKinds.Regular };
        var settings = PayrollPayCodeSettingsExtensions.DefaultsFor(code);

        settings.TaxTreatment[IncomeTaxCategories.IncomeTax] = treatment;
        settings.TaxTreatment[IncomeTaxCategories.SocialInsurance] = type == PayCodeClass.Deduction ? PayCodeTaxTreatment.Taxed : treatment;
        settings.FormBoxes = [.. boxes];
        code.Put(settings);

        return code;
    }

    [Fact]
    public void T4Boxes24And26_StayWithinTheYearsMaximums()
    {
        var regular = new PayCode { ItemId = "reg", Code = "REG", Class = PayCodeClass.Earning, Kind = PayCodeKinds.Regular };
        var settings = PayrollPayCodeSettingsExtensions.DefaultsFor(regular);

        settings.TaxTreatment[IncomeTaxCategories.IncomeTax] = PayCodeTaxTreatment.Taxed;
        settings.TaxTreatment[IncomeTaxCategories.SocialInsurance] = PayCodeTaxTreatment.Taxed;
        regular.Put(settings);

        // 26 pays of 3,500 (91,000 a year): EI and CPP worked out on each until their maximums, CPP2 above 74,600.
        var statements = Enumerable.Range(0, 26).Select(index =>
        {
            var pay = new DateOnly(2026, 1, 9).AddDays(index * 14);
            var lines = new List<PayStatementLine>
            {
                new() { Type = PayLineType.Earning, PayCodeId = "reg", Amount = 3500 },
            };

            if (index < 20)
            {
                lines.Add(new PayStatementLine { Type = PayLineType.Tax, TaxCode = CanadaIncomeTax.TaxCodes.EmploymentInsurance, Jurisdiction = "CA", TaxableWages = 3500, Amount = 57.05m });
            }

            if (index < 22)
            {
                lines.Add(new PayStatementLine { Type = PayLineType.Tax, TaxCode = CanadaIncomeTax.TaxCodes.Cpp, Jurisdiction = "CA", TaxableWages = 3500, Amount = 200m });
            }

            return new PayStatement { PayDate = pay, Lines = lines };
        }).ToList();

        var t4 = PayrollTaxFormRecipes.Form(PayrollTaxFormRecipes.Canada, CanadaTaxForms.FormT4);
        var codes = new Dictionary<string, PayCode> { ["reg"] = regular };
        var boxes = PayrollTaxFormRecipes.PersonFields(t4, statements, codes, 2026);

        // EI was worked out on 70,000 (the period reaching the maximum on all its pay): box 24 is 68,900. The pensionable
        // earnings are 91,000: box 26 is the YAMPE, 85,000.
        Assert.Equal((91000m, 68900m, 85000m), (boxes["14"], boxes["24"], boxes["26"]));

        // A person who paid no CPP or QPP has no pensionable earnings.
        Assert.Equal(0m, PayrollTaxFormRecipes.PersonFields(t4, [new PayStatement { PayDate = new DateOnly(2026, 3, 13), Lines = [new PayStatementLine { Type = PayLineType.Earning, PayCodeId = "reg", Amount = 1000 }] }], codes, 2026)["26"]);
    }

    [Fact]
    public void PayrollProject_ReferencesTheModulesOfItsFeatureDependencies()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "src", "Modules", "CrestApps.OrchardCore.Payroll", "CrestApps.OrchardCore.Payroll.csproj")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);

        var project = XDocument.Load(Path.Combine(directory.FullName, "src", "Modules", "CrestApps.OrchardCore.Payroll", "CrestApps.OrchardCore.Payroll.csproj"));
        var modules = project.Descendants("ProjectReference")
            .Where(reference => reference.Attribute("PrivateAssets")?.Value == "none")
            .Select(reference => Path.GetFileNameWithoutExtension(reference.Attribute("Include")!.Value.Replace('\\', Path.DirectorySeparatorChar)))
            .ToList();

        // So the packages of the Payroll feature's dependencies come along with Payroll's.
        Assert.Equal(["CrestApps.OrchardCore.Addresses", "CrestApps.OrchardCore.Approvals", "CrestApps.OrchardCore.Resources", "CrestApps.OrchardCore.Staff", "CrestApps.OrchardCore.Taxation"], modules.Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("046 454 286", true)]
    [InlineData("046-454-286", true)]
    [InlineData("130 692 544", true)]
    [InlineData("046 454 287", false)]
    [InlineData("046 454 28", false)]
    [InlineData("046 454 2860", false)]
    [InlineData("000 000 000", false)]
    [InlineData("O46 454 286", false)]
    public void ASocialInsuranceNumber_PassesItsCheckDigit(string sin, bool valid)
        => Assert.Equal(valid, CanadaSin.IsValid(sin));

    [Fact]
    public void ThePayProfileEditor_RefusesASinThatFailsItsCheckDigit_ForACanadianEmployerOnly()
    {
        var canadian = new Employer { Registrations = [new EmployerTaxRegistration { Jurisdiction = "CA" }] };
        var american = new Employer { CountryPack = "US" };

        Assert.True(CrestApps.OrchardCore.Payroll.Drivers.PayProfileDisplayDriver.RefusesTaxId(canadian, "046 454 287"));
        Assert.False(CrestApps.OrchardCore.Payroll.Drivers.PayProfileDisplayDriver.RefusesTaxId(canadian, "046 454 286"));
        Assert.True(CrestApps.OrchardCore.Payroll.Drivers.PayProfileDisplayDriver.RefusesTaxId(new Employer { CountryPack = "CA" }, "123-45-6789"));
        Assert.False(CrestApps.OrchardCore.Payroll.Drivers.PayProfileDisplayDriver.RefusesTaxId(american, "123-45-6789"));
    }

    [Fact]
    public async Task T4Xml_WritesEveryRequiredElement_AndNoEmptyOne()
    {
        var protection = new EphemeralDataProtectionProvider();
        var format = new T4XmlDataFileFormat(protection);
        var row = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["Year"] = 2026,
            ["BusinessNumber"] = "123456789RP0001",
            ["EmployerName"] = "Contoso Canada",
            ["ContactName"] = "Pat Lee",
            ["ContactPhone"] = "867 555 0100",
            ["ContactEmail"] = "pat@example.com",
            ["DentalBenefitsCode"] = 1,
            ["StaffMemberId"] = "kim",
            [T4SlipsDataSet.ProtectedSinField] = FileTaxIds.Protect(protection, "130 692 544"),

            // One name only, no address, and no EI or CPP earnings (an employee exempt from both).
            ["LastName"] = "Kim",
            ["ProvinceOfEmployment"] = "NU",
            ["Box14"] = 1200m,
        };
        var fields = row.Keys.Select(name => new DataField(name, name, DataFieldType.Text)).ToList();

        using var stream = new MemoryStream();

        await format.WriteAsync(stream, fields, Batches(fields, row), new DataFileOptions(), TestContext.Current.CancellationToken);

        // Read as the bytes an agency gets, so the encoding it declares is the one it has.
        stream.Position = 0;

        var xml = XDocument.Load(stream);
        var slip = xml.Descendants("T4Slip").Single();

        // The T4 XML specification's required elements of a slip, checked one by one (the CRA's XSD is not shipped
        // with the tests), with boxes 24 and 26 written at zero rather than left to be read as box 14.
        foreach (var path in new[] { "EMPE_NM/snm", "EMPE_ADDR/cntry_cd", "sin", "bn", "cpp_qpp_xmpt_cd", "ei_xmpt_cd", "rpt_tcd", "empt_prov_cd", "empr_dntl_ben_rpt_cd", "T4_AMT/empt_incamt", "T4_AMT/ei_insu_ern_amt", "T4_AMT/cpp_qpp_ern_amt" })
        {
            Assert.True(path.Split('/').Aggregate((XElement)slip, (element, name) => element?.Element(name)) is not null, path);
        }

        Assert.Equal(("130692544", "1", "0.00", "0.00"), (slip.Element("sin")!.Value, slip.Element("empr_dntl_ben_rpt_cd")!.Value, slip.Element("T4_AMT")!.Element("ei_insu_ern_amt")!.Value, slip.Element("T4_AMT")!.Element("cpp_qpp_ern_amt")!.Value));

        // Box 28: nothing of the year was pensionable or insurable.
        Assert.Equal(("1", "1"), (slip.Element("cpp_qpp_xmpt_cd")!.Value, slip.Element("ei_xmpt_cd")!.Value));

        // And the Summary's.
        var summary = xml.Descendants("T4Summary").Single();

        foreach (var path in new[] { "bn", "EMPR_NM/l1_nm", "tx_yr", "slp_cnt", "rpt_tcd", "T4_TAMT/tot_empt_incamt", "T4_TAMT/tot_itx_ddct_amt" })
        {
            Assert.True(path.Split('/').Aggregate((XElement)summary, (element, name) => element?.Element(name)) is not null, path);
        }

        // An optional element with nothing to say is left out, never written empty.
        Assert.Empty(xml.Descendants().Where(element => !element.HasElements && string.IsNullOrWhiteSpace(element.Value)).Select(element => element.Name.LocalName));
        Assert.Null(slip.Element("EMPE_NM")!.Element("gvn_nm"));

        // A SIN that fails its check digit, no dental benefits code or no province of employment: refused.
        async Task<string> RefusedAsync(string name, object value)
        {
            var changed = new Dictionary<string, object>(row, StringComparer.Ordinal) { [name] = value };

            using var refused = new MemoryStream();

            return (await Assert.ThrowsAsync<InvalidOperationException>(() => format.WriteAsync(refused, fields, Batches(fields, changed), new DataFileOptions(), TestContext.Current.CancellationToken))).Message;
        }

        Assert.Contains("check digit", await RefusedAsync(T4SlipsDataSet.ProtectedSinField, FileTaxIds.Protect(protection, "130 692 545")), StringComparison.Ordinal);
        Assert.Contains("dental benefits code", await RefusedAsync("DentalBenefitsCode", null), StringComparison.Ordinal);
        Assert.Contains("province of employment", await RefusedAsync("ProvinceOfEmployment", null), StringComparison.Ordinal);
        Assert.Contains("contact name and phone", await RefusedAsync("ContactPhone", null), StringComparison.Ordinal);
        Assert.Contains("contact email", await RefusedAsync("ContactEmail", null), StringComparison.Ordinal);

        // A SIN typed into the encrypted field, or encrypted by another site, is no SIN.
        Assert.Contains("full social insurance number", await RefusedAsync(T4SlipsDataSet.ProtectedSinField, "130 692 544"), StringComparison.Ordinal);
        Assert.Contains("full social insurance number", await RefusedAsync(T4SlipsDataSet.ProtectedSinField, FileTaxIds.Protect(new EphemeralDataProtectionProvider(), "130 692 544")), StringComparison.Ordinal);
    }

    [Fact]
    public async Task T4Xml_WritesTheSlipsAndSummary_AndRefusesAMissingNumber()
    {
        var protection = new EphemeralDataProtectionProvider();
        var format = new T4XmlDataFileFormat(protection);
        var values = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["Year"] = 2026,
            ["BusinessNumber"] = "123456789 RP 0001",
            ["EmployerName"] = "Contoso Canada",
            ["EmployerAddress"] = "1 King St W",
            ["EmployerCity"] = "Toronto",
            ["EmployerProvince"] = "ON",
            ["EmployerPostalCode"] = "M5H 1A1",
            ["ContactName"] = "Pat Lee",
            ["ContactPhone"] = "416-555-0100",
            ["ContactEmail"] = "pat@example.com",
            ["EmployerCpp"] = 290.49m,
            ["EmployerCpp2"] = 0m,
            ["EmployerEi"] = 114.10m,
            ["DentalBenefitsCode"] = 3,
            ["StaffMemberId"] = "lee",
            [T4SlipsDataSet.ProtectedSinField] = FileTaxIds.Protect(protection, "046 454 286"),
            ["FirstName"] = "Lee",
            ["LastName"] = "Park",
            ["Address"] = "2 Bay St",
            ["City"] = "Toronto",
            ["Province"] = "ON",
            ["PostalCode"] = "M5J 2N8",
            ["ProvinceOfEmployment"] = "ON",
            ["Box14"] = 5000m,
            ["Box16"] = 290.49m,
            ["Box18"] = 81.50m,
            ["Box22"] = 900m,
            ["Box24"] = 5000m,
            ["Box26"] = 5000m,
        };

        async Task<string> WriteAsync(Dictionary<string, object> row)
        {
            var fields = row.Keys.Select(name => new DataField(name, name, DataFieldType.Text)).ToList();

            using var stream = new MemoryStream();

            await format.WriteAsync(stream, fields, Batches(fields, row), new DataFileOptions(), TestContext.Current.CancellationToken);

            return System.Text.Encoding.UTF8.GetString(stream.ToArray());
        }

        var xml = XDocument.Parse((await WriteAsync(values)).TrimStart('﻿'));
        var slip = xml.Descendants("T4Slip").Single();
        var summary = xml.Descendants("T4Summary").Single();

        Assert.Equal("123456789RP0001", xml.Descendants("bn15").Single().Value);
        Assert.Equal(("046454286", "Park", "ON", "5000.00", "290.49", "900.00"), (slip.Element("sin")!.Value, slip.Element("EMPE_NM")!.Element("snm")!.Value, slip.Element("empt_prov_cd")!.Value, slip.Element("T4_AMT")!.Element("empt_incamt")!.Value, slip.Element("T4_AMT")!.Element("cpp_cntrb_amt")!.Value, slip.Element("T4_AMT")!.Element("itx_ddct_amt")!.Value));
        Assert.Equal(("2026", "1", "290.49", "114.10"), (summary.Element("tx_yr")!.Value, summary.Element("slp_cnt")!.Value, summary.Element("T4_TAMT")!.Element("tot_empr_cpp_amt")!.Value, summary.Element("T4_TAMT")!.Element("tot_empr_eip_amt")!.Value));

        // No full SIN, or no RP account: refused rather than written.
        await Assert.ThrowsAsync<InvalidOperationException>(() => WriteAsync(new Dictionary<string, object>(values, StringComparer.Ordinal) { [T4SlipsDataSet.ProtectedSinField] = null }));
        await Assert.ThrowsAsync<InvalidOperationException>(() => WriteAsync(new Dictionary<string, object>(values, StringComparer.Ordinal) { ["BusinessNumber"] = "123456789" }));
    }

    private static async IAsyncEnumerable<DataBatch> Batches(IReadOnlyList<DataField> fields, Dictionary<string, object> row)
    {
        await Task.Yield();

        yield return new DataBatch(fields, [[.. fields.Select(field => row[field.Name])]]);
    }

    internal static async Task<(PayRunTests.Setup Setup, Employer Employer)> SeedAsync(CalendarTestHarness harness, bool quebec)
    {
        var setup = await PayRunTests.SetUpAsync(harness);

        var employer = await harness.RunAsync(async services =>
        {
            var employers = services.GetRequiredService<IEmployerManager>();
            var employer = await employers.FindByIdAsync(setup.EmployerId);

            employer.Currency = "CAD";
            employer.Put(new CanadaEmployerSettings { DentalBenefitsCode = 3 });
            employer.Registrations =
            [
                new EmployerTaxRegistration { Jurisdiction = "CA", Agency = "CRA", AccountId = "123456789RP0001", DepositFrequency = DepositSchedules.TwiceMonthly },
                new EmployerTaxRegistration { Jurisdiction = "CA-QC", Agency = "Revenu Québec", AccountId = "1234567890TQ0001" },
            ];
            await employers.UpdateAsync(employer);

            var regular = await services.GetRequiredService<IPayCodeManager>().FindByCodeAsync("REG");
            var profile = (await services.GetRequiredService<IPayProfileManager>().ListByEmployersAsync([setup.EmployerId])).Single();

            static PayStatementLine Tax(string code, string jurisdiction, string category, PayLinePayer payer, decimal taxable, decimal amount, string remittedTo = null)
                => new() { Type = PayLineType.Tax, TaxCode = code, TaxCategory = category, Jurisdiction = jurisdiction, RemittedTo = remittedTo, Payer = payer, TaxableWages = taxable, Amount = amount };

            List<PayStatementLine> lines = quebec
                ?
                [
                    new PayStatementLine { Type = PayLineType.Earning, PayCodeId = regular.ItemId, Amount = 5000 },
                    Tax(CanadaIncomeTax.TaxCodes.FederalIncomeTax, "CA", IncomeTaxCategories.IncomeTax, PayLinePayer.Employee, 5000, 400),
                    Tax(CanadaIncomeTax.TaxCodes.QuebecIncomeTax, "CA-QC", IncomeTaxCategories.IncomeTax, PayLinePayer.Employee, 5000, 500),
                    Tax(CanadaIncomeTax.TaxCodes.Qpp, "CA-QC", IncomeTaxCategories.SocialInsurance, PayLinePayer.Employee, 5000, 298.04m),
                    Tax(CanadaIncomeTax.TaxCodes.Qpp + "-ER", "CA-QC", IncomeTaxCategories.SocialInsurance, PayLinePayer.Employer, 5000, 298.04m),
                    Tax(CanadaIncomeTax.TaxCodes.EmploymentInsuranceQuebec, "CA-QC", CanadaIncomeTax.Categories.InsurableEarnings, PayLinePayer.Employee, 5000, 65.00m, remittedTo: "CA"),
                    Tax(CanadaIncomeTax.TaxCodes.EmploymentInsuranceQuebec + "-ER", "CA-QC", CanadaIncomeTax.Categories.InsurableEarnings, PayLinePayer.Employer, 5000, 91.00m, remittedTo: "CA"),
                    Tax(CanadaIncomeTax.TaxCodes.Qpip, "CA-QC", CanadaIncomeTax.Categories.InsurableEarnings, PayLinePayer.Employee, 5000, 21.50m),
                    Tax(CanadaIncomeTax.TaxCodes.Qpip + "-ER", "CA-QC", CanadaIncomeTax.Categories.InsurableEarnings, PayLinePayer.Employer, 5000, 30.10m),
                    Tax(CanadaIncomeTax.TaxCodes.HealthServicesFund, "CA-QC", IncomeTaxCategories.IncomeTax, PayLinePayer.Employer, 5000, 82.50m),
                ]
                :
                [
                    new PayStatementLine { Type = PayLineType.Earning, PayCodeId = regular.ItemId, Amount = 5000 },
                    Tax(CanadaIncomeTax.TaxCodes.FederalIncomeTax, "CA", IncomeTaxCategories.IncomeTax, PayLinePayer.Employee, 5000, 600),
                    Tax("CA-ON-PIT", "CA-ON", IncomeTaxCategories.IncomeTax, PayLinePayer.Employee, 5000, 300, remittedTo: "CA"),
                    Tax(CanadaIncomeTax.TaxCodes.Cpp, "CA", IncomeTaxCategories.SocialInsurance, PayLinePayer.Employee, 5000, 290.49m),
                    Tax(CanadaIncomeTax.TaxCodes.Cpp + "-ER", "CA", IncomeTaxCategories.SocialInsurance, PayLinePayer.Employer, 5000, 290.49m),
                    Tax(CanadaIncomeTax.TaxCodes.EmploymentInsurance, "CA", CanadaIncomeTax.Categories.InsurableEarnings, PayLinePayer.Employee, 5000, 81.50m),
                    Tax(CanadaIncomeTax.TaxCodes.EmploymentInsurance + "-ER", "CA", CanadaIncomeTax.Categories.InsurableEarnings, PayLinePayer.Employer, 5000, 114.10m),
                ];

            await services.GetRequiredService<PayStatementStore>().CreateAsync(new PayStatement
            {
                ItemId = "castatement000000000000001",
                RunId = setup.RunId,
                Number = "1",
                EmployerId = setup.EmployerId,
                StaffMemberId = setup.StaffMemberId,
                ProfileId = profile.ItemId,
                PeriodStart = new DateOnly(2026, 11, 1),
                PeriodEnd = new DateOnly(2026, 11, 14),
                PayDate = new DateOnly(2026, 11, 20),
                Status = PayStatementStatus.Paid,
                Currency = "CAD",
                Gross = 5000,
                Snapshot = new PayStatementSnapshot { EmployeeName = "Lee Park" },
                Lines = lines,
            });

            return employer;
        });

        return (setup, employer);
    }

    internal static async Task<CalendarTestHarness> CreateHarnessAsync(Action<IServiceCollection> configure = null)
    {
        var harness = await PayRunTests.CreateHarnessAsync(services =>
        {
            services.AddPayrollFilingsCore();
            services.AddTaxFormFunctions<CanadaTaxFormFunctions>();
            configure?.Invoke(services);
        });

        await ShippedTaxAgencies.SeedAsync(harness, ShippedTaxAgencies.Canada);
        await PayrollTaxFormRecipes.SeedAsync(harness, PayrollTaxFormRecipes.Canada);

        return harness;
    }

    private sealed class NamedProvider : IIncomeTaxProvider
    {
        public NamedProvider(string name)
        {
            Name = name;
        }

        public string Name { get; }

        [JsonIgnore]
        public LocalizationSource DisplayName { get; } = LocalizationSource.Create<NamedProvider>("Named");

        public Task<IncomeTaxResult> CalculateAsync(IncomeTaxRequest request, CancellationToken cancellationToken = default)
            => Task.FromResult(new IncomeTaxResult());
    }

    private sealed class FixedProvider : IIncomeTaxProvider
    {
        private readonly IncomeTaxLine[] _lines;

        public FixedProvider(params IncomeTaxLine[] lines)
        {
            _lines = lines;
        }

        public string Name => "Fixed";

        [JsonIgnore]
        public LocalizationSource DisplayName { get; } = LocalizationSource.Create<FixedProvider>("Fixed");

        public Task<IncomeTaxResult> CalculateAsync(IncomeTaxRequest request, CancellationToken cancellationToken = default)
        {
            var result = new IncomeTaxResult();

            foreach (var line in _lines)
            {
                result.Lines.Add(line);
            }

            return Task.FromResult(result);
        }
    }
}
