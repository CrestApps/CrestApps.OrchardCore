using CrestApps.Core;
using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.Payroll.Core.Canada;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Taxation.Core.Canada;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.PlaywrightTests.Payroll;

/// <summary>
/// A Canadian company: its card with the remittance rules and employer levies, the remittance figures of a period, a
/// person's TD1 fields, their record of employment, and an amended T4 slip.
/// </summary>
public sealed class CanadaPayrollJourneyTests
{
    private readonly SiteFixture _site;

    public CanadaPayrollJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task TheRemittancesFigures_AreWhatThePeriodOwes_DueWhenTheCompanysRulesSay(string viewportName)
    {
        // Arrange
        var ids = await SeedAsync("remit-" + viewportName);

        await using var page = await _site.OpenAsync(Viewport.Named(viewportName));

        // Act: the 15th of August 2026 is a Saturday, and the Monday after it is entered as a holiday.
        await PayrollJourney.OpenAsync(page, $"Admin/payroll/employers/edit/{ids.EmployerId}", "canada-employer");
        await page.Page.GetByLabel("Move due dates off weekends and public holidays").CheckAsync();
        await page.Page.GetByLabel("Public holidays", new() { Exact = true }).FillAsync("2026-08-17");
        await page.Page.GetByLabel("Monthly, up to", new() { Exact = true }).FillAsync("900");
        await page.Page.GetByLabel("Twice a month, up to").FillAsync("2000");
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Add levy" }).ClickAsync();

        var levy = page.Page.Locator("[data-canada-levies] [data-repeater-row]").Last;

        await levy.GetByLabel("Levy", new() { Exact = true }).SelectOptionAsync("CA-ON-EHT");
        await levy.GetByLabel("Year", new() { Exact = true }).FillAsync("2026");
        await levy.GetByLabel("Rate", new() { Exact = true }).FillAsync("1.5");
        await PayrollJourney.CheckAsync(page, "canada-employer-filled");
        await SaveAsync(page);

        await PayrollJourney.OpenAsync(page, $"Admin/payroll/liabilities?employerId={ids.EmployerId}&year=2026", "canada-liabilities");
        await page.FollowPrivateAsync(page.Page.Locator("[data-list-management] .item").First.GetByRole(AriaRole.Link, new() { Name = "Remittance figures" }));

        // Assert
        await Assertions.Expect(page.Page.Locator("[data-remittance-total]")).ToHaveTextAsync("1,676.58");
        await Assertions.Expect(page.Page.Locator("[data-remittance-line='Pension']")).ToContainTextAsync("580.98");
        await Assertions.Expect(page.Page.Locator("[data-gross-payroll]")).ToHaveTextAsync("5,000.00");
        await Assertions.Expect(page.Page.GetByText("8/18/2026")).ToBeVisibleAsync();
        await PayrollJourney.CheckAsync(page, "canada-remittance");

        await PayrollJourney.OpenAsync(page, $"Admin/payroll/employers/edit/{ids.EmployerId}", "canada-employer-saved");
        await Assertions.Expect(page.Page.Locator("[data-canada-levies] [data-repeater-row]")).ToHaveCountAsync(1);
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task ARecordOfEmployment_IsPreparedFromTheStatements_AndNeedsItsReasonToBeIssued(string viewportName)
    {
        // Arrange
        var ids = await SeedAsync("roe-" + viewportName);

        await using var page = await _site.OpenAsync(Viewport.Named(viewportName));

        // Act
        await PayrollJourney.OpenAsync(page, "Admin/payroll/records-of-employment", "canada-roe-list");
        await PayrollJourney.OpenAsync(page, $"Admin/payroll/records-of-employment/create?profileId={ids.ProfileId}", "canada-roe-create");
        await page.Page.GetByLabel("Last day paid").FillAsync("2026-08-08");
        await page.SubmitAsync("Prepare");

        // Assert: two periods of 80 hours each.
        await Assertions.Expect(page.Page.Locator("[data-roe-totals]")).ToContainTextAsync("160.00");
        await Assertions.Expect(page.Page.Locator("[data-roe-totals]")).ToContainTextAsync("10,000.00");
        await PayrollJourney.CheckAsync(page, "canada-roe-edit");

        // Without its reason it can't be issued.
        await page.SubmitAsync("Save and mark as issued");
        await Assertions.Expect(page.Page.Locator(".message-error").First).ToBeVisibleAsync();

        await page.Page.GetByLabel("Reason code").FillAsync("A00");
        await SaveAsync(page);
        await PayrollJourney.OpenAsync(page, "Admin/payroll/records-of-employment", "canada-roe-listed");
        await Assertions.Expect(page.Page.Locator(".item", new() { HasText = ids.PersonName })).ToHaveCountAsync(1);
        await PayrollJourney.OpenAsync(page, "Admin/payroll/file-schemas", "canada-file-schemas");
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task AnAmendedT4_ShowsTheSlipAsFiledAndCorrect(string viewportName)
    {
        // Arrange: the filed slip said 100 more.
        var ids = await SeedAsync("t4a-" + viewportName);
        var filingId = await PayrollJourney.PrepareAsync(_site, ids, CanadaTaxForms.FormT4, 2026, 0);
        var amendmentId = await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var user = new System.Security.Claims.ClaimsPrincipal();
            var filings = services.GetRequiredService<IPayrollFilingManager>();
            var service = services.GetRequiredService<IPayrollFilingService>();
            var filing = await filings.FindByIdAsync(filingId);

            filing.People.Single().Boxes["14"] += 100;
            Assert.Empty((await service.MarkFiledAsync(filing, new DateOnly(2027, 2, 20), "REF", user, oldValuesConfirmed: true)).Errors);

            var result = await service.AmendAsync(filing, user);

            Assert.Empty(result.Errors);

            return result.Filing.ItemId;
        });

        await using var page = await _site.OpenAsync(Viewport.Named(viewportName));

        // Act
        await PayrollJourney.OpenAsync(page, $"Admin/payroll/filings/{amendmentId}", "canada-t4-amended");

        // Assert
        var slip = page.Page.Locator($"[data-schedule='{CanadaTaxForms.FormT4}.{CanadaSlipTypes.Amended}']");

        await Assertions.Expect(slip).ToContainTextAsync("10,100.00");
        await Assertions.Expect(slip).ToContainTextAsync("10,000.00");
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task ACommissionEmployeesTd1X_AndTheirFirstMonthOfCpp_AreEnteredOnThePayProfile(string viewportName)
    {
        // Arrange
        var ids = await SeedAsync("td1-" + viewportName);

        await using var page = await _site.OpenAsync(Viewport.Named(viewportName));

        // Act
        await PayrollJourney.OpenAsync(page, $"Admin/payroll/employees/edit/{ids.ProfileId}", "canada-pay-profile");
        await page.Page.Locator("[data-election-jurisdiction]").FillAsync("CA");
        await page.Page.Locator("#election-" + CanadaIncomeTax.Fields.CommissionRemuneration).FillAsync("90000");
        await page.Page.Locator("#election-" + CanadaIncomeTax.Fields.CommissionExpenses).FillAsync("10000");
        await page.Page.Locator("#election-" + CanadaIncomeTax.Fields.ContributionsFrom).FillAsync("2026-07-01");
        await page.Page.Locator("input[type=date][name$='NewEffectiveFrom']").FillAsync("2026-07-01");
        await PayrollJourney.CheckAsync(page, "canada-pay-profile-td1x");
        await SaveAsync(page);

        // Assert
        await page.GotoPrivateAsync($"Admin/payroll/employees/edit/{ids.ProfileId}");
        await Assertions.Expect(page.Page.Locator("tr", new() { HasText = "90000" }).First).ToContainTextAsync("TD1X");
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task ThePensionPlansNumber_IsCheckedAndKept_AndTheT4IsPrepared(string viewportName)
    {
        // Arrange
        var ids = await SeedAsync("plan-" + viewportName);

        await using var page = await _site.OpenAsync(Viewport.Named(viewportName));

        // Act: a number of four digits is refused, and one of seven is kept.
        await PayrollJourney.OpenAsync(page, $"Admin/payroll/employers/edit/{ids.EmployerId}", "canada-plan-empty");

        var number = page.Page.GetByLabel("Pension plan registration number (T4 box 50)");

        await number.FillAsync("1234");
        await page.SubmitAsync("Save");
        await Assertions.Expect(page.Page.Locator("[data-valmsg-for$='PensionPlanNumber']")).ToHaveTextAsync("A pension plan's registration number has seven digits.");
        await PayrollJourney.CheckAsync(page, "canada-plan-refused");
        await number.FillAsync("1234567");
        await SaveAsync(page);

        await PayrollJourney.OpenAsync(page, $"Admin/payroll/employers/edit/{ids.EmployerId}", "canada-plan-saved");

        // Assert
        await Assertions.Expect(number).ToHaveValueAsync("1234567");

        var filingId = await PayrollJourney.PrepareAsync(_site, ids, CanadaTaxForms.FormT4, 2026, 0);

        await PayrollJourney.OpenAsync(page, $"Admin/payroll/filings/{filingId}", "canada-t4");
    }

    // A company in Ontario registered with the CRA, monthly, and a person paid 5,000 in July and in August of 2026.
    private Task<PayrollJourneyIds> SeedAsync(string key)
        => PayrollJourney.SeedAsync(
            _site,
            key,
            codes =>
            [
                Statement(new DateOnly(2026, 7, 31), codes["REG"]),
                Statement(new DateOnly(2026, 8, 14), codes["REG"]),
            ],
            profile => profile.Elections = [],
            employer =>
            {
                employer.Currency = "CAD";
                employer.LegalName = employer.Name + " Canada Inc.";
                employer.Registrations = [new EmployerTaxRegistration { Jurisdiction = CanadaTaxAgencies.Federal, Agency = "CRA", AccountId = "123456789RP0001", DepositFrequency = DepositSchedules.Monthly }];
                employer.Put(new CanadaEmployerSettings { DentalBenefitsCode = 3 });
            },
            features: [PayrollConstants.Features.Canada, CrestApps.OrchardCore.Taxation.TaxationConstants.Feature.IncomeTaxCanada]);

    private static PayStatement Statement(DateOnly payDate, PayCode code)
        => PayrollJourney.Statement(
            payDate,
            PayrollJourney.Earn(code, 5000, 80, 62.5m),
            Tax(CanadaIncomeTax.TaxCodes.FederalIncomeTax, IncomeTaxCategories.IncomeTax, 600),
            Tax("CA-ON-PIT", IncomeTaxCategories.IncomeTax, 300, jurisdiction: "CA-ON"),
            Tax(CanadaIncomeTax.TaxCodes.Cpp, IncomeTaxCategories.SocialInsurance, 290.49m),
            Tax(CanadaIncomeTax.TaxCodes.Cpp + "-ER", IncomeTaxCategories.SocialInsurance, 290.49m, PayLinePayer.Employer),
            Tax(CanadaIncomeTax.TaxCodes.EmploymentInsurance, CanadaIncomeTax.Categories.InsurableEarnings, 81.50m),
            Tax(CanadaIncomeTax.TaxCodes.EmploymentInsurance + "-ER", CanadaIncomeTax.Categories.InsurableEarnings, 114.10m, PayLinePayer.Employer));

    private static PayStatementLine Tax(string code, string category, decimal amount, PayLinePayer payer = PayLinePayer.Employee, string jurisdiction = CanadaTaxAgencies.Federal)
    {
        var line = PayrollJourney.Tax(code, jurisdiction, 5000, amount, payer);

        line.TaxCategory = category;
        line.RemittedTo = jurisdiction == CanadaTaxAgencies.Federal ? null : CanadaTaxAgencies.Federal;

        return line;
    }

    private static async Task SaveAsync(SitePage page)
    {
        await page.SubmitAsync("Save");
    }
}
