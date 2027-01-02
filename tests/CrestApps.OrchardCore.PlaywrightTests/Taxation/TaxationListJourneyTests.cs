using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Taxation;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.PlaywrightTests.Taxation;

/// <summary>
/// The lists of Taxation, each on a site where only its own feature is turned on. The sites are tenants of their own,
/// because the features of the shared site turn on CrestApps Resources, which defines the script the lists need.
/// </summary>
public sealed class TaxationListJourneyTests
{
    private const string California = "California sales tax";
    private const string Texas = "Texas sales tax";

    private readonly SiteFixture _site;

    public TaxationListJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task Administrator_SearchesAndDeletesTaxRegistrations_WhenOnlySalesTaxIsOn(string viewportName)
    {
        // Arrange
        var tenant = await CreateTenantAsync(TaxationConstants.Feature.Taxation);

        await AddRegistrationsAsync(tenant);

        await using var page = await OpenAsync(tenant, viewportName);
        var list = new AdminListPage(page);

        // Act and assert: the search box filters the list.
        await page.GotoAsync("Admin/taxation/registrations");
        await list.AssertHasItsScriptsAndStylesAsync();
        await Assertions.Expect(list.VisibleRows).ToHaveCountAsync(2);
        await list.CheckAsync("tax-registrations");
        await list.SearchAsync("texas");
        await Assertions.Expect(list.VisibleRows).ToHaveCountAsync(1);
        await Assertions.Expect(list.Row(California)).ToBeHiddenAsync();

        // Deleting asks first, and keeps the registration when the answer is no.
        await list.AskAsync(list.Row(Texas));
        await Assertions.Expect(list.Question).ToContainTextAsync("Delete the tax registration?");
        await page.ScreenshotAsync("tax-registrations-delete");
        await list.AnswerAsync(confirm: false);
        await Assertions.Expect(list.Row(Texas)).ToBeVisibleAsync();

        await list.AskAsync(list.Row(Texas));
        await list.AnswerAsync(confirm: true);
        await Assertions.Expect(list.Row(Texas)).ToHaveCountAsync(0);
        await Assertions.Expect(list.Row(California)).ToBeVisibleAsync();
        Assert.Empty(page.Problems);
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task Administrator_PicksAKindOfIncomeTaxRule_WhenOnlyIncomeTaxIsOn(string viewportName)
    {
        // Arrange
        var tenant = await CreateTenantAsync(TaxationConstants.Feature.IncomeTax);

        await using var page = await OpenAsync(tenant, viewportName);
        var list = new AdminListPage(page);
        var kinds = page.Page.Locator("#modalAddIncomeTaxRule");

        // Act and assert
        await page.GotoAsync("Admin/taxation/income-tax-rules");
        await list.AssertHasItsScriptsAndStylesAsync();
        await Assertions.Expect(page.Page.GetByText("No income tax rule has been added yet.")).ToBeVisibleAsync();
        await Assertions.Expect(kinds).ToBeHiddenAsync();
        await list.CheckAsync("income-tax-rules-empty");

        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Add income tax rule" }).ClickAsync();
        await Assertions.Expect(kinds).ToBeVisibleAsync();
        await Assertions.Expect(kinds.Locator(".card")).ToHaveCountAsync(4);
        await page.ScreenshotAsync("income-tax-rules-add");
        await kinds.Locator(".card").Filter(new() { HasText = "Flat rate" }).GetByRole(AriaRole.Link, new() { Name = "Add" }).ClickAsync();
        await Assertions.Expect(page.Page.Locator("input[name='IncomeTaxRule.Name']")).ToBeVisibleAsync();
        Assert.Empty(page.Problems);
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task Administrator_SearchesEditsAndAddsReciprocityAgreements_WhenUnitedStatesIncomeTaxIsOn(string viewportName)
    {
        // Arrange: turning the feature on adds the agreements from their recipe.
        var tenant = await CreateTenantAsync(TaxationConstants.Feature.IncomeTaxUnitedStates);

        await using var page = await OpenAsync(tenant, viewportName);
        var list = new AdminListPage(page);

        // Act and assert
        await page.GotoAsync("Admin/taxation/reciprocity-agreements");
        await list.AssertHasItsScriptsAndStylesAsync();
        await Assertions.Expect(list.VisibleRows).ToHaveCountAsync(60);
        await list.SearchAsync("nj-165");
        await Assertions.Expect(list.VisibleRows).ToHaveCountAsync(1);
        await list.CheckAsync("reciprocity-agreements");

        // An agreement that ends gets a last day.
        await list.VisibleRows.First.GetByRole(AriaRole.Link, new() { Name = "US-NJ for residents of US-PA" }).ClickAsync();
        await page.Page.GetByLabel("To", new() { Exact = true }).FillAsync("2027-06-30");
        await page.ScreenshotAsync("reciprocity-agreement-edit");
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Save" }).ClickAsync();
        await Assertions.Expect(page.Page.GetByText("The reciprocity agreement has been updated.")).ToBeVisibleAsync();

        // The same two states can't have two agreements on one day.
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Add reciprocity agreement" }).ClickAsync();
        await page.Page.GetByLabel("State of work").FillAsync("us-nj");
        await page.Page.GetByLabel("State of residence").FillAsync("us-pa");
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Save" }).ClickAsync();
        await Assertions.Expect(page.Page.Locator(".text-danger").GetByText("There is already an agreement of these two states on some of these days.")).ToBeVisibleAsync();
        await page.ScreenshotAsync("reciprocity-agreement-refused");

        await page.Page.GetByLabel("From", new() { Exact = true }).FillAsync("2027-07-01");
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Save" }).ClickAsync();
        await Assertions.Expect(page.Page.GetByText("The reciprocity agreement has been added.")).ToBeVisibleAsync();
        await Assertions.Expect(list.VisibleRows).ToHaveCountAsync(61);
        Assert.Empty(page.Problems);
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task Administrator_SearchesEditsAndAddsExpectedTaxes_WhenCanadaIncomeTaxIsOn(string viewportName)
    {
        // Arrange: turning the feature on adds the taxes from their recipe.
        var tenant = await CreateTenantAsync(TaxationConstants.Feature.IncomeTaxCanada);

        await using var page = await OpenAsync(tenant, viewportName);
        var list = new AdminListPage(page);

        // Act and assert
        await page.GotoAsync("Admin/taxation/expected-taxes");
        await list.AssertHasItsScriptsAndStylesAsync();
        await Assertions.Expect(list.VisibleRows).ToHaveCountAsync(33);
        await list.SearchAsync("ca-on");
        await Assertions.Expect(list.VisibleRows).ToHaveCountAsync(2);
        await list.CheckAsync("expected-taxes");

        // A repealed tax gets a last day.
        await list.VisibleRows.First.GetByRole(AriaRole.Link, new() { Name = "CA-ON-EHT" }).ClickAsync();
        await Assertions.Expect(page.Page.GetByLabel("Only some employers or people owe it")).ToBeCheckedAsync();
        await page.Page.GetByLabel("To", new() { Exact = true }).FillAsync("2027-06-30");
        await page.ScreenshotAsync("expected-tax-edit");
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Save" }).ClickAsync();
        await Assertions.Expect(page.Page.GetByText("The expected tax has been updated.")).ToBeVisibleAsync();

        // A tax is in the list once.
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Add expected tax" }).ClickAsync();
        await page.Page.GetByLabel("Tax code").FillAsync("ca-on-eht");
        await page.Page.GetByLabel("Jurisdiction", new() { Exact = true }).FillAsync("ca-on");
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Save" }).ClickAsync();
        await Assertions.Expect(page.Page.Locator(".text-danger").GetByText("The tax CA-ON-EHT is already in the list.")).ToBeVisibleAsync();

        await page.Page.GetByLabel("Tax code").FillAsync("ca-on-new");
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Save" }).ClickAsync();
        await Assertions.Expect(page.Page.GetByText("The expected tax has been added.")).ToBeVisibleAsync();
        await Assertions.Expect(list.VisibleRows).ToHaveCountAsync(34);
        Assert.Empty(page.Problems);
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task Administrator_SearchesAndEditsWithholdingCertificates_WhenUnitedStatesIncomeTaxIsOn(string viewportName)
    {
        // Arrange: turning the feature on adds the certificates from their recipe.
        var tenant = await CreateTenantAsync(TaxationConstants.Feature.IncomeTaxUnitedStates);

        await using var page = await OpenAsync(tenant, viewportName);
        var list = new AdminListPage(page);

        // Act and assert
        await page.GotoAsync("Admin/taxation/withholding-certificates");
        await list.AssertHasItsScriptsAndStylesAsync();

        // The recipe gains a certificate with each state, so the number isn't checked.
        Assert.True(await list.VisibleRows.CountAsync() >= 42);
        await list.SearchAsync("georgia");
        await Assertions.Expect(list.VisibleRows).ToHaveCountAsync(1);
        await list.CheckAsync("withholding-certificates");

        // Georgia's form has five lines, and two empty ones to add to it.
        await list.VisibleRows.First.GetByRole(AriaRole.Link, new() { Name = "Form G-4 (Georgia)" }).ClickAsync();
        await Assertions.Expect(page.Page.Locator("[data-certificate-line]")).ToHaveCountAsync(7);
        await page.ScreenshotAsync("withholding-certificate-edit");

        // A line needs both its names.
        await page.Page.GetByLabel("Label", new() { Exact = true }).Nth(5).FillAsync("Union member");
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Save" }).ClickAsync();
        await Assertions.Expect(page.Page.Locator(".text-danger").GetByText("Each line needs a stored name and a label.")).ToBeVisibleAsync();

        await page.Page.GetByLabel("Stored name", new() { Exact = true }).Nth(5).FillAsync("UnionMember");
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Save" }).ClickAsync();
        await Assertions.Expect(page.Page.GetByText("The withholding certificate has been updated.")).ToBeVisibleAsync();

        // The choices and the order are as they were, and the new line is last.
        await page.Page.GetByRole(AriaRole.Link, new() { Name = "Form G-4 (Georgia)" }).ClickAsync();
        await Assertions.Expect(page.Page.Locator("[data-certificate-line]")).ToHaveCountAsync(8);
        await Assertions.Expect(page.Page.Locator("textarea").First).ToHaveValueAsync(new System.Text.RegularExpressions.Regex("A = A: single"));
        await Assertions.Expect(page.Page.GetByLabel("Label", new() { Exact = true }).Nth(5)).ToHaveValueAsync("Union member");
        Assert.Empty(page.Problems);
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task Administrator_OpensTheEmptyTaxForms_WhenOnlyTaxFormsIsOn(string viewportName)
    {
        // Arrange
        var tenant = await CreateTenantAsync(TaxationConstants.Feature.TaxForms);

        await using var page = await OpenAsync(tenant, viewportName);
        var list = new AdminListPage(page);

        // Act: a form needs a source, which Payroll or Tax Returns adds, so on this site the list stays empty.
        await page.GotoAsync("Admin/taxation/tax-forms");

        // Assert
        await list.AssertHasItsScriptsAndStylesAsync();
        await Assertions.Expect(page.Page.GetByText("No tax form has been added yet.")).ToBeVisibleAsync();
        await list.CheckAsync("tax-forms-empty");
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task Administrator_SearchesTaxReturns_AndKeepsATaxFormInUse_WhenOnlyTaxReturnsIsOn(string viewportName)
    {
        // Arrange: a registration that files each quarter, and the generic return form.
        var tenant = await CreateTenantAsync(TaxationConstants.Feature.Returns);

        await AddRegistrationsAsync(tenant, new TaxFilingSchedule { Frequency = TaxFilingFrequencies.Quarterly });
        await _site.Host.InTenantAsync(tenant.Name, services => OrchardTestHost.RunHarvestedRecipeAsync(services, "TaxReturnsGenericForm"));

        await using var page = await OpenAsync(tenant, viewportName);
        var list = new AdminListPage(page);

        // Act and assert: the periods of both registrations are listed, and the search box filters them.
        await page.GotoAsync("Admin/taxation/returns");
        await list.AssertHasItsScriptsAndStylesAsync();

        var periods = await list.VisibleRows.CountAsync();

        Assert.True(periods >= 2, $"The list shows {periods} periods.");

        // The year's select picker is the admin theme's, which shows no focus on its button.
        await list.CheckAsync("tax-returns", "focus-visible: button \"20");
        await list.SearchAsync("texas");
        await Assertions.Expect(list.VisibleRows).ToHaveCountAsync(periods / 2);

        await page.GotoAsync("Admin/taxation/tax-forms");
        await list.AssertHasItsScriptsAndStylesAsync();
        await Assertions.Expect(list.VisibleRows).ToHaveCountAsync(1);
        await list.CheckAsync("tax-forms");
        await list.AskAsync(list.VisibleRows.First);
        await Assertions.Expect(list.Question).ToContainTextAsync("Delete the tax form?");
        await list.AnswerAsync(confirm: true);

        // Both registrations file with the form, so it is kept and the page says why.
        await Assertions.Expect(page.Page.GetByText("is in use and can't be removed")).ToBeVisibleAsync();
        await Assertions.Expect(list.VisibleRows).ToHaveCountAsync(1);
        Assert.Empty(page.Problems);
    }

    private async Task<TestTenant> CreateTenantAsync(string feature)
    {
        if (_site.Host is null)
        {
            Assert.Skip("The test sets up a tenant on the hosted site.");
        }

        return await _site.Host.CreateTenantAsync(OrchardTestHost.BlankRecipe, feature);
    }

    private async Task<SitePage> OpenAsync(TestTenant tenant, string viewportName)
    {
        var page = await _site.OpenAsync(tenant.BaseAddress, Viewport.Named(viewportName));

        await page.SignInAsync(TestSiteLogin.UserName, TestSiteLogin.Password);

        return page;
    }

    private Task AddRegistrationsAsync(TestTenant tenant, TaxFilingSchedule filing = null)
        => _site.Host.InTenantAsync(tenant.Name, async services =>
        {
            var registrations = services.GetRequiredService<IMerchantTaxRegistrationStore>();

            foreach (var (name, jurisdiction) in new[] { (California, "US-CA"), (Texas, "US-TX") })
            {
                await registrations.CreateAsync(new MerchantTaxRegistration
                {
                    ItemId = Guid.NewGuid().ToString("n")[..26],
                    Name = name,
                    JurisdictionId = jurisdiction,
                    TaxType = "SalesTax",
                    EffectiveFromUtc = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                    Filing = filing?.Clone(),
                });
            }
        });
}
