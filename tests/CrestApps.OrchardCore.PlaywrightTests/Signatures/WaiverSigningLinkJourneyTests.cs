using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing.Playwright;
using CrestApps.OrchardCore.Waivers.Core.Services;
using CrestApps.OrchardCore.Waivers.Models;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.PlaywrightTests.Signatures;

/// <summary>
/// Staff ask for a signature of a waiver: the form, then the page that shows the link once, which opens the signing page
/// with the waiver's text.
/// </summary>
public sealed class WaiverSigningLinkJourneyTests
{
    private readonly SiteFixture _site;

    public WaiverSigningLinkJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports
    {
        get
        {
            var data = new TheoryData<string>();

            foreach (var viewport in Viewport.All)
            {
                data.Add(viewport.Name);
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task StaffAskForASignature_AndGetTheLinkOnce(string viewportName)
    {
        // Arrange
        await using var page = await _site.OpenAsync(Viewport.Named(viewportName));

        if (_site.Host is null)
        {
            Assert.Skip("The journey adds its waiver on the hosted site.");
        }

        var documentId = await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var document = new WaiverDocument
            {
                ItemId = Guid.NewGuid().ToString("n"),
                Name = "Climbing waiver",
                AllowSigningOnBehalf = true,
                Versions = [new WaiverDocumentVersion { Number = 1, Body = "<p>I climb at my own risk.</p>", PublishedUtc = DateTime.UtcNow }],
            };

            await services.GetRequiredService<WaiverDocumentStore>().CreateAsync(document, TestContext.Current.CancellationToken);

            return document.ItemId;
        });

        // Act: the form.
        var formName = $"Waiver-request-signature-{viewportName}";
        var response = await page.GotoAsync($"Admin/waivers/{documentId}/request-signature");
        var formAccessibility = await page.CheckAccessibilityAsync();
        var formUx = await page.CheckUxAsync();
        await page.ScreenshotAsync(formName);

        // The picker adds what its search found as an option and selects it; the blank site has no party to search for.
        await page.Page.EvaluateAsync("() => document.querySelector('select[name=SignedFor]').add(new Option('Cleo Climber', 'Customer:journey', true, true))");
        await page.Page.Locator("#SignerName").FillAsync("Cleo Climber");
        await page.Page.Locator(".action-bar-bottom button[type=submit]").ClickAsync();

        // Act: the link.
        var link = page.Page.Locator("[data-waiver-sign-url]");
        await link.WaitForAsync();
        var signUrl = await link.InputValueAsync();
        var linkName = $"Waiver-signing-link-{viewportName}";
        var linkAccessibility = await page.CheckAccessibilityAsync();
        var linkUx = await page.CheckUxAsync();
        await page.ScreenshotAsync(linkName);

        await using var signer = await _site.OpenAsync(Viewport.Named(viewportName), signedIn: false);
        await signer.Page.GotoAsync(signUrl);

        // Assert
        Assert.True(response?.Ok, $"The form answered {response?.Status}.");

        // A select picker shows no focus in Orchard Core's admin theme: the picker's style takes the outline away and the
        // theme's takes the shadow that replaces it, as on Admin/Features.
        PageAssert.NoFindings(formName, page, formAccessibility, formUx, ["focus-visible: button \"Choose who it is for\""]);
        PageAssert.NoFindings(linkName, page, linkAccessibility, linkUx, []);
        Assert.Contains("I climb at my own risk.", await signer.Page.ContentAsync(), StringComparison.Ordinal);
    }
}
