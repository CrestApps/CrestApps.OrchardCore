using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.PlaywrightTests.Payroll;

/// <summary>
/// What the payroll tax journeys share: the shipped rules of a state, where the company works, and a person's pay.
/// </summary>
internal static class PayrollTaxPages
{
    // A pay date the shipped rules of 2027 cover.
    public const string On = "2027-03-10";

    public static async Task AddRulesAsync(this PayrollSiteFixture payroll, params string[] recipes)
    {
        foreach (var recipe in recipes)
        {
            await payroll.InTenantAsync(services => OrchardTestHost.RunHarvestedRecipeAsync(services, recipe));
        }
    }

    public static Task ChangeCompanyAsync(this PayrollSiteFixture payroll, Action<Employer> change)
        => payroll.InTenantAsync(async services =>
        {
            var employers = services.GetRequiredService<IEmployerManager>();
            var employer = await employers.FindByIdAsync(payroll.EmployerId);

            change(employer);
            await employers.UpdateAsync(employer);
        });

    public static async Task<EmployeePayProfile> AddPaidPersonAsync(this PayrollSiteFixture payroll, string name, string region, string city, string postalCode, decimal pay)
    {
        var added = await payroll.AddPersonAsync(name);

        await payroll.InTenantAsync(async services =>
        {
            var profiles = services.GetRequiredService<IPayProfileManager>();
            var profile = await profiles.FindByIdAsync(added.ItemId);

            profile.HomeAddress = new Address { AddressLine1 = "1 Main Street", City = city, Region = region, PostalCode = postalCode, Country = "US" };
            await profiles.UpdateAsync(profile);

            var items = services.GetRequiredService<IPayItemManager>();
            var item = await items.NewAsync();

            item.ProfileId = profile.ItemId;
            item.PayCodeId = (await services.GetRequiredService<IPayCodeManager>().FindByCodeAsync("SAL")).ItemId;
            item.Amount = pay;
            item.StaffMemberId = profile.StaffMemberId;
            item.EmployerId = profile.EmployerId;
            item.StartDate = new DateOnly(2026, 1, 1);
            await items.CreateAsync(item);
        });

        return added;
    }

    /// <summary>
    /// Opens a page with someone's pay, and confirms the password when the site asks for it.
    /// </summary>
    /// <param name="page">The browser page, signed in.</param>
    /// <param name="path">The path.</param>
    /// <returns>The page's response.</returns>
    public static async Task<IResponse> GotoPrivateAsync(this SitePage page, string path)
    {
        var response = await page.GotoAsync(path);

        return await page.ConfirmPasswordAsync() ? await page.GotoAsync(path) : response;
    }

    /// <summary>
    /// Follows a link to a page with someone's pay, and confirms the password when the site asks for it, which goes on to
    /// the page.
    /// </summary>
    /// <param name="page">The browser page.</param>
    /// <param name="link">The link.</param>
    /// <returns>A task.</returns>
    public static async Task FollowPrivateAsync(this SitePage page, ILocator link)
    {
        // The mark is gone once another document has replaced this one.
        await page.Page.EvaluateAsync("() => { window.crestAppsBeforeSubmit = true; }");
        await link.ClickAsync();
        await page.Page.WaitForFunctionAsync("() => !window.crestAppsBeforeSubmit && document.readyState === 'complete'");
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await page.ConfirmPasswordAsync();
    }

    // Confirms the password when the page asks for it, and says whether it did.
    private static async Task<bool> ConfirmPasswordAsync(this SitePage page)
    {
        var password = page.Page.GetByLabel("Your password");

        if (await password.CountAsync() == 0)
        {
            return false;
        }

        await password.FillAsync(TestSiteLogin.Password);
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Confirm", Exact = true }).ClickAsync();
        await Assertions.Expect(password).ToHaveCountAsync(0);
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        return true;
    }

    /// <summary>
    /// The findings of the company page's currency list and the coverage page's filters: on a phone, the bootstrap-select
    /// script lays the browser's own list over its button, and the button it hides shows no focus.
    /// </summary>
    /// <param name="page">The browser page.</param>
    /// <returns>The starts of the findings.</returns>
    public static IReadOnlyList<string> UpstreamFindings(SitePage page)
        => page.Viewport.IsMobile ? ["focus-visible: button \"USD - US Dollar\":", "focus-visible: button \"CAD - Canadian Dollar\":", "focus-visible: button \"Every jurisdiction\":", "focus-visible: button \"Used on this site\":", "focus-visible: button \"2027\":"] : [];

    /// <summary>
    /// Submits a form and waits for the answer, so the next page isn't opened before the save is done. When the answer is
    /// a page that asks for the password, it is confirmed.
    /// </summary>
    /// <param name="page">The browser page.</param>
    /// <param name="button">The button's text.</param>
    /// <returns>A task.</returns>
    public static async Task SubmitAsync(this SitePage page, string button)
    {
        var submit = page.Page.GetByRole(AriaRole.Button, new() { Name = button, Exact = true });

        // Less used buttons are in the action bar's menu on a phone.
        if (!await submit.First.IsVisibleAsync())
        {
            await page.Page.Locator(".action-bar-bottom [data-bs-toggle='dropdown']").First.ClickAsync();
            submit = page.Page.Locator(".action-bar-bottom .dropdown-menu.show").GetByText(button, new() { Exact = true });
        }

        // The mark is gone once another document has replaced this one.
        await page.Page.EvaluateAsync("() => { window.crestAppsBeforeSubmit = true; }");
        await submit.First.ClickAsync();
        await page.Page.WaitForFunctionAsync("() => !window.crestAppsBeforeSubmit && document.readyState === 'complete'");
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await page.ConfirmPasswordAsync();
    }

    /// <summary>
    /// An employer's rate for a tax, as an agency's notice gives it.
    /// </summary>
    /// <param name="taxCode">The tax.</param>
    /// <param name="rate">The rate, a percentage.</param>
    /// <returns>The rate from 2026 on.</returns>
    public static EmployerTaxValue Rate(string taxCode, decimal rate)
        => new() { TaxCode = taxCode, Rates = [new DatedRate { EffectiveFrom = new DateOnly(2026, 1, 1), Rate = rate }] };

    public static Task PreviewAsync(this SitePage page, EmployeePayProfile profile)
        => page.GotoPrivateAsync($"Admin/payroll/employees/preview/{profile.ItemId}?on={On}");

    public static async Task CheckAsync(this SitePage page, string name)
    {
        var accessibility = await page.CheckAccessibilityAsync();
        var ux = await page.CheckUxAsync();

        await page.ScreenshotAsync(name);
        PageAssert.NoFindings(name, page, accessibility, ux, UpstreamFindings(page));
    }
}
