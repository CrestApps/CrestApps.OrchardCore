using CrestApps.Core.Services;
using CrestApps.OrchardCore.Banking;
using CrestApps.OrchardCore.Banking.AchOrigination;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.PlaywrightTests.Banking;

/// <summary>
/// The question the admin asks before a record is deleted shows the name of the record exactly as it was typed: markup in
/// it never runs, and an apostrophe is not shown as a code.
/// </summary>
public sealed class ConfirmDialogNameTests
{
    private readonly SiteFixture _site;

    public ConfirmDialogNameTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task ANameWithMarkup_IsShownAsItWasTyped_AndNeverRuns(string viewportName)
    {
        // Arrange
        var name = $"O'Brien & Sons {viewportName} <img src=x onerror=\"window.nameRan=true\">";
        var id = await AddOriginatorAsync(name);

        await using var page = await _site.OpenAsync(Viewport.Named(viewportName));
        var response = await page.GotoAsync("Admin/banking/ach-originators");
        var selector = $"a[href*='ach-originators/delete/{id}']";
        var delete = page.Page.Locator(selector).First;

        Assert.True(response?.Ok, $"The list answered {response?.Status}.");

        if (!await delete.IsVisibleAsync())
        {
            await page.Page.Locator(".dropdown, .btn-group, .dropup")
                .Filter(new() { Has = page.Page.Locator(selector) }).Last
                .Locator("[data-bs-toggle='dropdown']").First.ClickAsync();
        }

        // Act
        await delete.ClickAsync();

        // Assert
        var message = page.Page.Locator(".modal.show .modal-body");

        await Assertions.Expect(message).ToContainTextAsync($"Delete the ACH originator {name}?");
        await Assertions.Expect(message.Locator("img")).ToHaveCountAsync(0);
        await page.ScreenshotAsync("confirm-dialog-name");
        Assert.False(await page.Page.EvaluateAsync<bool>("() => window.nameRan === true"), "The name ran as a script.");
        Assert.Empty(page.Problems);

        // Answered, it deletes the record, which leaves nothing behind for the other tests of the site.
        await page.Page.Locator(".modal.show #modalOkButton").ClickAsync();
        await Assertions.Expect(page.Page.Locator(selector)).ToHaveCountAsync(0);
    }

    private async Task<string> AddOriginatorAsync(string name)
    {
        if (_site.Host is null)
        {
            Assert.Skip("The test adds its record on the hosted site.");
        }

        await _site.Host.EnableFeaturesAsync(
            ShellSettings.DefaultShellName,
            BankingConstants.Features.Banking,
            AchOriginationConstants.Features.AchOrigination);

        return await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var profile = new AchOriginatorProfile
            {
                ItemId = Guid.NewGuid().ToString("n")[..26],
                Name = name,
                CompanyName = "CONTOSO LTD",
            };

            await services.GetRequiredService<INamedCatalog<AchOriginatorProfile>>().CreateAsync(profile);

            return profile.ItemId;
        });
    }
}
