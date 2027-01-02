using System.Text.RegularExpressions;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Taxation;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.PlaywrightTests.Payroll;

/// <summary>
/// Setting up TaxBandits and filing Form 941 with it: the keys are entered, the employer says who signs, and the filing's
/// page offers it and lists what is missing. A form TaxBandits doesn't take says to file it with the agency. Nothing is sent: a test never calls TaxBandits.
/// </summary>
public sealed class TaxBanditsJourneyTests : IClassFixture<PayrollSiteFixture>
{
    private const string Feature = "CrestApps.OrchardCore.TaxBandits";

    private readonly PayrollSiteFixture _payroll;

    public TaxBanditsJourneyTests(PayrollSiteFixture payroll)
    {
        _payroll = payroll;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task TaxBandits_IsSetUp_AndOfferedForForm941(string viewportName)
    {
        // Arrange: pay of a past quarter for each width.
        await using var page = await _payroll.OpenAsync(viewportName);
        var name = "Ira Stone " + viewportName;
        var quarter = viewportName == "desktop" ? 1 : 2;
        var year = _payroll.Today.Year - 1;

        await _payroll.InTenantAsync(async services =>
        {
            var features = services.GetRequiredService<IShellFeaturesManager>();

            await features.EnableFeaturesAsync((await features.GetAvailableFeaturesAsync()).Where(feature => feature.Id is TaxationConstants.Feature.EFiling or Feature), force: true);
        });
        await _payroll.AddStatementAsync(await _payroll.AddPersonAsync(name), name, new DateOnly(year, quarter * 3, 5), 5000, new PayStatementLine
        {
            Type = PayLineType.Tax,
            TaxCode = UnitedStatesTaxCodes.IncomeTax,
            TaxCategory = IncomeTaxCategories.IncomeTax,
            Jurisdiction = "US",
            Payer = PayLinePayer.Employee,
            TaxableWages = 5000,
            Amount = 400,
        });

        var filingId = await PrepareAsync(UnitedStatesTaxForms.Form941, quarter);

        // Act: the live account's keys are saved, and never shown again.
        await page.GotoPrivateAsync("Admin/Settings/taxbandits");
        await page.CheckAsync("taxbandits-settings");

        var clientId = page.Page.Locator("input[name$='Live.ClientId']");

        await clientId.FillAsync("journey-client");
        await page.Page.Locator("input[name$='Live.ClientSecret.Value']").FillAsync("journey-secret");
        await page.Page.Locator("input[name$='Live.UserToken.Value']").FillAsync("journey-token");

        // Enter saves. It never presses "Test the connection", which comes first on the page.
        await clientId.PressAsync("Enter");
        await Assertions.Expect(page.Page.GetByText("Returns are filed with these keys.")).ToBeVisibleAsync();
        await Assertions.Expect(clientId).ToHaveValueAsync("journey-client");
        Assert.DoesNotContain("journey-secret", await page.Page.ContentAsync(), StringComparison.Ordinal);
        await page.CheckAsync("taxbandits-settings-saved");

        // The employer says who signs, with which PIN, and what it is on Form W-3.
        await page.GotoPrivateAsync("Admin/payroll/company");
        await page.Page.GetByLabel("Title of the person who signs").SelectOptionAsync(new SelectOptionValue { Index = 1 });
        await page.Page.Locator("input[name='Employer.Pin.Value']").FillAsync("9876543210");
        await Assertions.Expect(page.Page.GetByLabel("Kind of payer on Form W-3")).ToHaveValueAsync("REGULAR941");
        await page.Page.GetByLabel("Kind of employer on Form W-3").SelectOptionAsync("NONGOVT501C");
        await page.CheckAsync("taxbandits-employer");
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Save", Exact = true }).First.ClickAsync();
        await page.Page.WaitForLoadStateAsync();
        await page.GotoPrivateAsync("Admin/payroll/company");
        await Assertions.Expect(page.Page.GetByText("A PIN is saved.")).ToBeVisibleAsync();
        await Assertions.Expect(page.Page.GetByLabel("Kind of employer on Form W-3")).ToHaveValueAsync("NONGOVT501C");

        // The filing offers it, and says what the employer still lacks before anything is sent.
        await page.GotoPrivateAsync("Admin/payroll/filings/" + filingId);

        var card = page.Page.Locator("[data-e-filing]");
        var option = card.GetByLabel("File as").Locator("option", new() { HasTextRegex = new Regex("TaxBandits") });

        await card.GetByLabel("File as").SelectOptionAsync(await option.GetAttributeAsync("value"));
        await Assertions.Expect(card.GetByLabel("Balance due is paid by")).ToBeVisibleAsync();
        await page.CheckAsync("taxbandits-filing");
        await card.GetByRole(AriaRole.Button, new() { Name = "File electronically" }).ClickAsync();

        // Assert
        await Assertions.Expect(page.Page.GetByText("The employer has no contact name.").First).ToBeVisibleAsync();
        await page.CheckAsync("taxbandits-filing-missing");

        // A correction of the quarter goes on Form 941-X, which asks what the filing doesn't say.
        await page.GotoPrivateAsync("Admin/payroll/filings/" + await AmendAsync(filingId));
        await card.GetByLabel("File as").SelectOptionAsync(await option.GetAttributeAsync("value"));
        await card.GetByLabel("Tax reported too high").SelectOptionAsync("CLAIM");
        await card.GetByLabel("Employees' share of it").SelectOptionAsync("REPAID");
        await card.GetByLabel("What was wrong").FillAsync("The income tax withheld was typed wrong.");
        await card.ScrollIntoViewIfNeededAsync();
        await page.CheckAsync("taxbandits-correction");
        await card.GetByRole(AriaRole.Button, new() { Name = "File electronically" }).ClickAsync();
        await Assertions.Expect(page.Page.GetByText("Confirm that the Forms W-2 or W-2c with the right amounts were filed").First).ToBeVisibleAsync();

        // What was typed is still there.
        await Assertions.Expect(card.GetByLabel("What was wrong")).ToHaveValueAsync("The income tax withheld was typed wrong.");
        await Assertions.Expect(card.GetByLabel("Tax reported too high")).ToHaveValueAsync("CLAIM");
        await page.CheckAsync("taxbandits-correction-missing");

        // A form TaxBandits isn't sent, such as a correction of Form 940, says so.
        var notSentId = await _payroll.InTenantAsync(async services =>
        {
            var filings = services.GetRequiredService<IPayrollFilingManager>();
            var original = await filings.NewAsync();
            var correction = await filings.NewAsync();

            original.Status = PayrollFilingStatus.Filed;
            correction.AmendsId = original.ItemId;

            foreach (var filing in new[] { original, correction })
            {
                filing.EmployerId = _payroll.EmployerId;
                filing.Form = UnitedStatesTaxForms.Form940;
                filing.Year = year;
                await filings.CreateAsync(filing);
            }

            return correction.ItemId;
        });

        await page.GotoPrivateAsync("Admin/payroll/filings/" + notSentId);
        await Assertions.Expect(card.Locator("[data-not-sent-from-here]")).ToBeVisibleAsync();
        await page.CheckAsync("taxbandits-filing-not-sent");

        // The year's Forms W-2 list the states that get copies, each with a page that sends them.
        var wagesId = await _payroll.InTenantAsync(async services =>
        {
            var filings = services.GetRequiredService<IPayrollFilingManager>();
            var wages = await filings.NewAsync();

            wages.EmployerId = _payroll.EmployerId;
            wages.Form = UnitedStatesTaxForms.FormW2;
            wages.Year = year;
            wages.People = [new PayrollFilingPerson
            {
                ProfileId = (await services.GetRequiredService<IPayProfileManager>().GetAllAsync()).First().ItemId,
                Name = name,
                Boxes = new() { ["1"] = 50000, ["2"] = 5000 },
                JurisdictionAmounts = [.. new[] { "US-AL", "US-CA", "US-OH" }.Select(state => new PayrollFilingJurisdictionAmount { Jurisdiction = state, Wages = 20000, Tax = 500 })],
            }];
            await filings.CreateAsync(wages);

            return wages.ItemId;
        });

        await page.GotoPrivateAsync("Admin/payroll/filings/" + wagesId);

        var states = page.Page.Locator("[data-state-copies]");

        await Assertions.Expect(states.GetByText("Sent with the state's yearly form, which isn't prepared yet")).ToBeVisibleAsync();
        await Assertions.Expect(states.GetByText("TaxBandits sends this state no copies")).ToBeVisibleAsync();
        await states.ScrollIntoViewIfNeededAsync();
        await page.CheckAsync("taxbandits-states");
        await states.GetByRole(AriaRole.Link, new() { Name = "Open the copies for OH" }).ClickAsync();
        await Assertions.Expect(page.Page.GetByRole(AriaRole.Cell, new() { Name = name })).ToBeVisibleAsync();
        await page.CheckAsync("taxbandits-state-copies");
        await card.GetByRole(AriaRole.Button, new() { Name = "File electronically" }).ClickAsync();
        await Assertions.Expect(page.Page.GetByText("The employer has no account ID for US-OH").First).ToBeVisibleAsync();
        await Assertions.Expect(page.Page).ToHaveURLAsync(new Regex("/state-copies/OH$"));
        await page.CheckAsync("taxbandits-state-copies-missing");

        // Amended Forms W-2 list only the states with a change, each with what was filed and what is right.
        var correctionId = await _payroll.InTenantAsync(async services =>
        {
            var filings = services.GetRequiredService<IPayrollFilingManager>();
            var original = await filings.FindByIdAsync(wagesId);
            var correction = await filings.NewAsync();
            var person = original.People[0];

            original.Status = PayrollFilingStatus.Filed;
            await filings.UpdateAsync(original);
            correction.EmployerId = original.EmployerId;
            correction.Form = original.Form;
            correction.Year = original.Year;
            correction.AmendsId = original.ItemId;
            correction.People = [new PayrollFilingPerson
            {
                ProfileId = person.ProfileId,
                Name = person.Name,
                Boxes = new() { ["1"] = 50000, ["2"] = 5000 },
                JurisdictionAmounts = [.. person.JurisdictionAmounts.Select(amount => new PayrollFilingJurisdictionAmount { Jurisdiction = amount.Jurisdiction, Wages = amount.Wages, Tax = amount.Jurisdiction == "US-CA" ? amount.Tax : 450 })],
            }];
            await filings.CreateAsync(correction);

            return correction.ItemId;
        });

        await page.GotoPrivateAsync("Admin/payroll/filings/" + correctionId);
        await Assertions.Expect(states.GetByText("TaxBandits sends this state no corrections")).ToHaveCountAsync(1);
        await Assertions.Expect(states.GetByRole(AriaRole.Link)).ToHaveCountAsync(1);
        await states.ScrollIntoViewIfNeededAsync();
        await page.CheckAsync("taxbandits-state-corrections");
        await states.GetByRole(AriaRole.Link, new() { Name = "Open the corrections for OH" }).ClickAsync();
        await Assertions.Expect(page.Page.GetByRole(AriaRole.Cell, new() { Name = "450.00" })).ToBeVisibleAsync();
        await Assertions.Expect(page.Page.GetByRole(AriaRole.Cell, new() { Name = "500.00" })).ToBeVisibleAsync();
        await page.CheckAsync("taxbandits-state-correction");

        // Forms 1099-NEC list the states the contractors were paid for, and their amendment the states with a change.
        var contractorsId = await _payroll.InTenantAsync(services => AddContractorsAsync(services, null, 5000));

        await page.GotoPrivateAsync("Admin/payroll/filings/" + contractorsId);
        await Assertions.Expect(states.GetByText("States' copies of Forms 1099-NEC")).ToBeVisibleAsync();
        await Assertions.Expect(states.GetByText("TaxBandits sends this state no copies")).ToHaveCountAsync(1);
        await states.ScrollIntoViewIfNeededAsync();
        await page.CheckAsync("taxbandits-contractor-states");
        await states.GetByRole(AriaRole.Link, new() { Name = "Open the copies for NC" }).ClickAsync();
        await Assertions.Expect(page.Page.GetByRole(AriaRole.Columnheader, new() { Name = "State income", Exact = true })).ToBeVisibleAsync();
        await Assertions.Expect(page.Page.GetByRole(AriaRole.Cell, new() { Name = "5,000.00" })).ToBeVisibleAsync();
        await page.CheckAsync("taxbandits-contractor-copies");

        await page.GotoPrivateAsync("Admin/payroll/filings/" + await _payroll.InTenantAsync(services => AddContractorsAsync(services, contractorsId, 5100)));
        await states.GetByRole(AriaRole.Link, new() { Name = "Open the corrections for NC" }).ClickAsync();
        await Assertions.Expect(page.Page.GetByRole(AriaRole.Cell, new() { Name = "5,100.00" })).ToBeVisibleAsync();
        await card.GetByRole(AriaRole.Button, new() { Name = "File electronically" }).ClickAsync();
        await Assertions.Expect(page.Page.GetByText("these ones were filed another way").First).ToBeVisibleAsync();
        await page.CheckAsync("taxbandits-contractor-correction");

        // A state's withholding return asks what its adjustment corrects, and says what the employer lacks.
        var stateId = await _payroll.InTenantAsync(async services =>
        {
            var forms = services.GetRequiredService<ITaxFormManager>();

            if (await forms.FindByNameAsync("US-GA-G7") is null)
            {
                var form = await forms.NewAsync();

                form.Name = "US-GA-G7";
                form.DisplayName = "Georgia Form G-7";
                form.Jurisdiction = "US-GA";
                form.Enabled = true;
                await forms.CreateAsync(form);
            }

            var employers = services.GetRequiredService<IEmployerManager>();
            var employer = await employers.FindByIdAsync(_payroll.EmployerId);

            employer.Registrations = [.. employer.Registrations.Where(registration => registration.Jurisdiction != "US-GA"), new EmployerTaxRegistration { Jurisdiction = "US-GA", AccountId = " ", DepositFrequency = DepositSchedules.Quarterly }];
            await employers.UpdateAsync(employer);

            var filings = services.GetRequiredService<IPayrollFilingManager>();
            var filing = await filings.NewAsync();

            filing.EmployerId = _payroll.EmployerId;
            filing.Form = "US-GA-G7";
            filing.Year = year;
            filing.Quarter = quarter;
            filing.Boxes = new() { ["B"] = 300, ["C"] = -20, ["D"] = 280 };
            await filings.CreateAsync(filing);

            return filing.ItemId;
        });

        await page.GotoPrivateAsync("Admin/payroll/filings/" + stateId);
        await card.GetByLabel("File as").SelectOptionAsync(await option.GetAttributeAsync("value"));
        await card.GetByLabel("What the adjustment corrects").FillAsync("Typed wrong in the last quarter");
        await card.ScrollIntoViewIfNeededAsync();
        await page.CheckAsync("taxbandits-state-return");
        await card.GetByRole(AriaRole.Button, new() { Name = "File electronically" }).ClickAsync();
        await Assertions.Expect(page.Page.GetByText("The employer has no withholding account for US-GA").First).ToBeVisibleAsync();
        await Assertions.Expect(card.GetByLabel("What the adjustment corrects")).ToHaveValueAsync("Typed wrong in the last quarter");
        await page.CheckAsync("taxbandits-state-return-missing");

        // A state's unemployment return asks facts of each person's pay profile.
        var profileId = await _payroll.InTenantAsync(async services => (await services.GetRequiredService<IPayProfileManager>().GetAllAsync()).First().ItemId);

        await page.GotoPrivateAsync("Admin/payroll/employees/edit/" + profileId);

        var occupation = page.Page.GetByLabel("Occupation code");

        await occupation.FillAsync("43-3031");
        await page.Page.GetByLabel("Work area code").FillAsync("31");
        await page.Page.GetByLabel("Gender").SelectOptionAsync("Female");
        await occupation.ScrollIntoViewIfNeededAsync();
        await page.CheckAsync("taxbandits-profile");
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Save", Exact = true }).First.ClickAsync();
        await page.Page.WaitForLoadStateAsync();
        await page.GotoPrivateAsync("Admin/payroll/employees/edit/" + profileId);
        await Assertions.Expect(occupation).ToHaveValueAsync("43-3031");
        await Assertions.Expect(page.Page.GetByLabel("Gender")).ToHaveValueAsync("Female");

        // Vermont's asks whether the employer approved TaxBandits there, and Maine's for a license on the employer.
        var vermontId = await _payroll.InTenantAsync(async services =>
        {
            var forms = services.GetRequiredService<ITaxFormManager>();

            if (await forms.FindByNameAsync("US-VT-C101") is null)
            {
                var form = await forms.NewAsync();

                form.Name = "US-VT-C101";
                form.DisplayName = "Vermont Form C-101";
                form.Jurisdiction = "US-VT";
                form.Enabled = true;
                await forms.CreateAsync(form);
            }

            var employers = services.GetRequiredService<IEmployerManager>();
            var employer = await employers.FindByIdAsync(_payroll.EmployerId);

            employer.Registrations = [.. employer.Registrations.Where(registration => registration.Jurisdiction != "US-ME"), new EmployerTaxRegistration { Jurisdiction = "US-ME", AccountId = "4535434512" }];
            await employers.UpdateAsync(employer);

            var filings = services.GetRequiredService<IPayrollFilingManager>();
            var filing = await filings.NewAsync();

            filing.EmployerId = _payroll.EmployerId;
            filing.Form = "US-VT-C101";
            filing.Year = year;
            filing.Quarter = quarter;
            await filings.CreateAsync(filing);

            return filing.ItemId;
        });

        await page.GotoPrivateAsync("Admin/payroll/filings/" + vermontId);
        await card.GetByLabel("File as").SelectOptionAsync(await option.GetAttributeAsync("value"));

        var approved = card.GetByLabel("The employer approved TaxBandits on Vermont's site");

        await approved.CheckAsync();
        await card.ScrollIntoViewIfNeededAsync();
        await page.CheckAsync("taxbandits-vermont");
        await card.GetByRole(AriaRole.Button, new() { Name = "File electronically" }).ClickAsync();
        await Assertions.Expect(page.Page.GetByText("tax code US-VT-SUI").First).ToBeVisibleAsync();
        await Assertions.Expect(approved).ToBeCheckedAsync();

        await page.GotoPrivateAsync("Admin/payroll/company");

        var license = page.Page.GetByLabel("Maine payroll processor license");

        await license.ScrollIntoViewIfNeededAsync();
        await page.CheckAsync("taxbandits-maine-license");
        await license.FillAsync("ans1983");
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Save", Exact = true }).First.ClickAsync();
        await page.Page.WaitForLoadStateAsync();
        await page.GotoPrivateAsync("Admin/payroll/company");
        await Assertions.Expect(license).ToHaveValueAsync("ANS1983");

        async Task<string> AddContractorsAsync(IServiceProvider services, string amendsId, decimal paid)
        {
            var filings = services.GetRequiredService<IPayrollFilingManager>();

            if (amendsId is not null && await filings.FindByIdAsync(amendsId) is { } original)
            {
                original.Status = PayrollFilingStatus.Filed;
                await filings.UpdateAsync(original);
            }

            var filing = await filings.NewAsync();

            filing.EmployerId = _payroll.EmployerId;
            filing.Form = UnitedStatesTaxForms.Form1099Nec;
            filing.Year = year;
            filing.AmendsId = amendsId;
            filing.People = [new PayrollFilingPerson
            {
                ProfileId = (await services.GetRequiredService<IPayProfileManager>().GetAllAsync()).First().ItemId,
                Name = name,
                Boxes = new() { ["1"] = paid + 3000 },
                JurisdictionAmounts = [new() { Jurisdiction = "US-NC", Wages = paid }, new() { Jurisdiction = "US-TX", Wages = 3000 }],
            }];
            await filings.CreateAsync(filing);

            return filing.ItemId;
        }

        Task<string> AmendAsync(string id)
            => _payroll.InTenantAsync(async services =>
            {
                var filings = services.GetRequiredService<IPayrollFilingService>();
                var filing = await services.GetRequiredService<IPayrollFilingManager>().FindByIdAsync(id);
                var filed = await filings.MarkFiledAsync(filing, _payroll.Today, "journey", null, oldValuesConfirmed: true);

                Assert.True(filed.Succeeded, string.Join(" ", filed.Errors));

                var amended = await filings.AmendAsync(filed.Filing, null);

                Assert.True(amended.Succeeded, string.Join(" ", amended.Errors));

                // Less income tax was withheld than the filed form says.
                amended.Filing.Boxes["3"] = amended.Filing.Boxes.GetValueOrDefault("3") - 50;
                await services.GetRequiredService<IPayrollFilingManager>().UpdateAsync(amended.Filing);

                return amended.Filing.ItemId;
            });

        Task<string> PrepareAsync(string form, int period)
            => _payroll.InTenantAsync(async services =>
            {
                var employer = await services.GetRequiredService<IEmployerManager>().FindByIdAsync(_payroll.EmployerId);
                var result = await services.GetRequiredService<IPayrollFilingService>().PrepareAsync(employer, form, year, period, null);

                Assert.True(result.Succeeded, string.Join(" ", result.Errors));

                return result.Filing.ItemId;
            });
    }
}
