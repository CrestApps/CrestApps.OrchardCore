using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.OutboundRules;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.OutboundRules.Services;
using CrestApps.OrchardCore.PhoneNumbers;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Telephony;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.PlaywrightTests.OutboundRules;

/// <summary>
/// The pages of the outbound rules: an administrator checks a number, reads why a call was refused, prints the rules of a
/// place for a lawyer, writes their review down, and makes the site's own limits stricter.
/// </summary>
public sealed class OutboundRulesJourneyTests
{
    private const string FloridaNumber = "+13055550147";

    // The pickers' own style: bootstrap-select draws no ring on its buttons.
    private static readonly string[] _upstreamFindings =
    [
        "focus-visible: button \"All ",
        "focus-visible: button \"Any time\"",
        "focus-visible: button \"Florida",
        "focus-visible: button \"Choose places\"",

        // Orchard Core's pager is a few pixels wider than a small phone when a list has many pages.
        "horizontal-overflow: page is 379 px wide in a 375 px viewport (div.container-fluid, a.page-link)",
    ];

    private readonly SiteFixture _site;

    public OutboundRulesJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    [Theory]
    [InlineData("desktop")]
    [InlineData("phone")]
    public async Task Administrator_ChecksANumber_ReadsADecision_AndWritesAReviewDown(string viewportName)
    {
        if (_site.Host is null)
        {
            Assert.Skip("The test sets up a tenant on the hosted site.");
        }

        // Arrange
        var tenant = await _site.Host.CreateTenantAsync(OrchardTestHost.BlankRecipe, "CrestApps.OrchardCore.Telephony");

        await _site.Host.InTenantAsync(tenant.Name, SeedAsync);
        await using var page = await _site.OpenAsync(tenant.BaseAddress, Viewport.Named(viewportName));
        await page.SignInAsync(TestSiteLogin.UserName, TestSiteLogin.Password);

        await CheckANumberAsync(page);
        await ReadADecisionAsync(page);
        await ReviewFloridaAsync(page);
        await ChangeTheLimitsAsync(page);

        Assert.Empty(page.Problems);
    }

    private static async Task CheckANumberAsync(SitePage page)
    {
        await page.GotoAsync("Admin/outbound-rules/check");
        await CheckAsync(page, "outbound-check-empty");

        // A number nobody can read is said at its field.
        await page.Page.Locator("#Number").FillAsync("12");
        await Submit(page, "Check").ClickAsync();
        await Assertions.Expect(page.Page.Locator("[data-valmsg-for='Number']")).ToContainTextAsync("Enter a phone number");

        // No lawyer reviewed the rules yet, so an automated text that sells is refused at any time of the day.
        await page.Page.Locator("#Number").FillAsync("(305) 555-0147");
        await page.Page.Locator("#Way").SelectOptionAsync(new SelectOptionValue { Label = "A text is sent automatically" });
        await Submit(page, "Check").ClickAsync();

        var answer = page.Page.Locator("[data-answer]");

        await Assertions.Expect(answer).ToHaveAttributeAsync("data-answer", nameof(OutboundOutcome.Refused));
        await Assertions.Expect(answer).ToContainTextAsync("305-555-0147");
        await Assertions.Expect(page.Page.Locator("[data-fact='location']")).ToContainTextAsync("Florida");
        await CheckAsync(page, "outbound-check-refused");
    }

    private static async Task ReadADecisionAsync(SitePage page)
    {
        await page.GotoAsync("Admin/outbound-decisions");
        await Assertions.Expect(page.Page.Locator("a[href*='/outbound-decisions/']:visible", new() { HasText = "305-555-0147" })).Not.ToHaveCountAsync(0);
        await CheckAsync(page, "outbound-decisions");

        // Another number finds nothing, and says so.
        await page.Page.Locator("#search-box").FillAsync("+12125550100");
        await page.Page.Locator("#search-box").PressAsync("Enter");
        await Assertions.Expect(page.Page.GetByText("Nothing was decided about this number.")).ToBeVisibleAsync();

        await page.Page.Locator("#search-box").FillAsync("305-555-0147");
        await page.Page.Locator("#search-box").PressAsync("Enter");
        await page.Page.Locator("a[href*='/outbound-decisions/']:visible", new() { HasText = "305-555-0147" }).First.ClickAsync();
        await Assertions.Expect(page.Page.Locator("[data-decision]")).ToBeVisibleAsync();
        await Assertions.Expect(page.Page.Locator("[data-contact-time]").First).ToContainTextAsync("New York");
        await page.Page.Locator("details > summary").First.ClickAsync();
        await CheckAsync(page, "outbound-decision-detail");
    }

    private static async Task ReviewFloridaAsync(SitePage page)
    {
        await page.GotoAsync("Admin/outbound-rules");
        await Assertions.Expect(page.Page.Locator("[data-review-needed]")).ToBeVisibleAsync();
        await CheckAsync(page, "outbound-rules");

        await page.GotoAsync("Admin/outbound-rules?Options.Place=US-FL");
        await Assertions.Expect(page.Page.Locator("[data-review-status='Unreviewed']:visible")).Not.ToHaveCountAsync(0);
        await page.Page.Locator("a[href*='/outbound-rules/rule/']:visible").First.ClickAsync();
        await CheckAsync(page, "outbound-rule-detail");

        await page.GotoAsync("Admin/outbound-rules/sheet/US-FL");
        await CheckAsync(page, "outbound-rule-sheet");

        await page.GotoAsync("Admin/outbound-rules/review?place=US-FL");
        await page.Page.Locator("#Reviewer").FillAsync("J. Doe, Doe Law");
        await page.Page.Locator("#Reference").FillAsync("File 2027-12");
        await page.Page.Locator("#IsStated").CheckAsync();
        await CheckAsync(page, "outbound-review");
        await Submit(page, "Confirm").ClickAsync();
        await Assertions.Expect(page.Page.GetByText("has been written down")).ToBeVisibleAsync();

        await page.GotoAsync("Admin/outbound-rules?Options.Place=US-FL");
        await Assertions.Expect(page.Page.Locator("[data-review-status='Reviewed']:visible")).Not.ToHaveCountAsync(0);
        await Assertions.Expect(page.Page.Locator("[data-review-status='Unreviewed']:visible")).ToHaveCountAsync(0);
        await CheckAsync(page, "outbound-rules-reviewed");
    }

    private static async Task ChangeTheLimitsAsync(SitePage page)
    {
        await page.GotoAsync($"Admin/Settings/{OutboundRulesConstants.SettingsGroupId}");

        var maximum = page.Page.Locator("input[name$='.MaximumAttempts']");

        await maximum.FillAsync("2");
        await page.Page.Locator("textarea[name$='.VerifiedCallerIds']").FillAsync("(212) 555-0199");
        await CheckAsync(page, "outbound-settings");
        await Submit(page, "Save").ClickAsync();
        await Assertions.Expect(maximum).ToHaveValueAsync("2");
        await Assertions.Expect(page.Page.Locator("textarea[name$='.VerifiedCallerIds']")).ToHaveValueAsync("+12125550199");
    }

    private static async Task SeedAsync(IServiceProvider services)
    {
        var gate = services.GetRequiredService<IOutboundRulesGate>();

        foreach (var (technology, purpose) in new[]
        {
            (OutboundTechnology.HumanDialed, ConsentPurposes.Marketing),
            (OutboundTechnology.HumanDialed, ConsentPurposes.Transactional),
            (OutboundTechnology.AutomatedDialing | OutboundTechnology.ArtificialVoice, ConsentPurposes.Marketing),
        })
        {
            await gate.AuthorizeAsync(new OutboundContactRequest
            {
                SourceKey = TelephonyOutboundSources.SoftPhone,
                Channel = ConsentChannels.Phone,
                Purpose = purpose,
                Technology = technology,
                Destination = PhoneNumber.FromE164(FloridaNumber),
                AttemptKey = $"journey-{technology}-{purpose}",
            });
        }
    }

    private static ILocator Submit(SitePage page, string name)
        => page.Page.Locator(".action-bar-bottom").GetByRole(AriaRole.Button, new() { Name = name, Exact = true });

    private static async Task CheckAsync(SitePage page, string name)
    {
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await page.ScreenshotAsync(name);
        PageAssert.NoFindings(name, page, await page.CheckAccessibilityAsync(), await page.CheckUxAsync(), _upstreamFindings);
    }
}
