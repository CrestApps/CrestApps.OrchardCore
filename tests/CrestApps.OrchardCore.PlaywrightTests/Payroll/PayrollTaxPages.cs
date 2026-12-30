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

    public static async Task<EmployeePayProfile> AddPaidPersonAsync(this PayrollSiteFixture payroll, string name, string region, string city, decimal pay)
    {
        var added = await payroll.AddPersonAsync(name);

        await payroll.InTenantAsync(async services =>
        {
            var profiles = services.GetRequiredService<IPayProfileManager>();
            var profile = await profiles.FindByIdAsync(added.ItemId);

            profile.HomeAddress = new Address { AddressLine1 = "1 Main Street", City = city, Region = region, Country = "US" };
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

        var password = page.Page.GetByLabel("Your password");

        if (await password.CountAsync() == 0)
        {
            return response;
        }

        await password.FillAsync(TestSiteLogin.Password);
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Confirm", Exact = true }).ClickAsync();
        await Assertions.Expect(password).ToHaveCountAsync(0);
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        return await page.GotoAsync(path);
    }

    public static Task PreviewAsync(this SitePage page, EmployeePayProfile profile)
        => page.GotoPrivateAsync($"Admin/payroll/employees/preview/{profile.ItemId}?on={On}");

    public static async Task CheckAsync(this SitePage page, string name)
    {
        var accessibility = await page.CheckAccessibilityAsync();
        var ux = await page.CheckUxAsync();

        await page.ScreenshotAsync(name);
        PageAssert.NoFindings(name, page, accessibility, ux, []);
    }
}
