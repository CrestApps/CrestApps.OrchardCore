using CrestApps.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Models;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Playwright;
using OrchardCore.Entities;
using IIdGenerator = OrchardCore.Entities.IIdGenerator;

namespace CrestApps.OrchardCore.PlaywrightTests.OutboundRules;

/// <summary>
/// The check of a whole campaign: a person checks a broadcast before they send it, sees who can't be texted and why, and
/// opens one of them.
/// </summary>
public sealed class OutboundPreviewJourneyTests
{
    private const string BroadcastName = "Spring offer";

    // The pickers' own style: bootstrap-select draws no ring on its buttons.
    private static readonly string[] _upstreamFindings =
    [
        "focus-visible: button \"All reasons\"",
    ];

    private readonly SiteFixture _site;

    public OutboundPreviewJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    [Theory]
    [InlineData("desktop")]
    [InlineData("phone")]
    public async Task APerson_ChecksABroadcast_AndOpensARefusedContact(string viewportName)
    {
        if (_site.Host is null)
        {
            Assert.Skip("The test sets up a tenant on the hosted site.");
        }

        // Arrange
        var tenant = await _site.Host.CreateTenantAsync(
            OrchardTestHost.BlankRecipe,
            "CrestApps.OrchardCore.Omnichannel.Messaging.Sms",
            "CrestApps.OrchardCore.Omnichannel.Managements");

        await _site.Host.InTenantAsync(tenant.Name, SeedAsync);
        await using var page = await _site.OpenAsync(tenant.BaseAddress, Viewport.Named(viewportName));
        await page.SignInAsync(TestSiteLogin.UserName, TestSiteLogin.Password);

        // Act: the draft leads to its check, which hasn't run.
        await page.GotoAsync("Admin/messaging/broadcasts");
        await CheckAsync(page, "outbound-preview-broadcasts");
        await page.Page.Locator("a[href*='/outbound-rules/preview/']").First.EvaluateAsync("link => link.click()");
        await Assertions.Expect(page.Page.GetByText("Nobody is called or texted")).ToBeVisibleAsync();
        await CheckAsync(page, "outbound-preview-empty");

        await Submit(page, "Check contacts").ClickAsync();
        await FinishAsync(page, tenant.Name);

        // Assert
        await Assertions.Expect(page.Page.Locator("[data-preview-state='Done']")).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await Assertions.Expect(page.Page.Locator("[data-preview-count='Refused']")).ToContainTextAsync("3");
        await Assertions.Expect(page.Page.Locator("[data-preview-reasons]")).ToContainTextAsync("Florida");
        await CheckAsync(page, "outbound-preview-results");

        await page.Page.Locator("a[href*='/outbound-rules/preview/broadcast/']", new() { HasText = "305-555-0102" }).First.ClickAsync();
        await Assertions.Expect(page.Page.Locator("[data-answer]")).ToHaveAttributeAsync("data-answer", nameof(OutboundOutcome.Refused));
        await CheckAsync(page, "outbound-preview-contact");

        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Back to contacts" }).ClickAsync();
        await Assertions.Expect(page.Page.Locator("[data-preview-state='Done']")).ToBeVisibleAsync();

        // An activity load has the same check. This one names no subject flow, so it says what is missing.
        await page.GotoAsync("Admin/omnichannel/activity/batches");
        await page.Page.Locator("a[href*='/outbound-rules/preview/activity-load/']").First.EvaluateAsync("link => link.click()");
        await Submit(page, "Check contacts").ClickAsync();
        await FinishAsync(page, tenant.Name);
        await Assertions.Expect(page.Page.Locator("[data-preview-state='Failed']")).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await CheckAsync(page, "outbound-preview-failed");

        Assert.Empty(page.Problems);
    }

    // The check runs in the background, every minute, and the page asks for its state again by itself.
    private async Task FinishAsync(SitePage page, string tenantName)
    {
        await Assertions.Expect(page.Page.Locator("[data-preview-state='Running']")).ToBeVisibleAsync();
        await _site.Host.InTenantAsync(tenantName, RunAsync);
        await Assertions.Expect(page.Page.Locator("[data-preview-state='Running']")).ToBeHiddenAsync(new() { Timeout = 15_000 });
    }

    private static async Task SeedAsync(IServiceProvider services)
    {
        var ids = services.GetRequiredService<IIdGenerator>();
        var endpoints = services.GetRequiredService<ICatalogManager<OmnichannelChannelEndpoint>>();
        var endpoint = await endpoints.NewAsync();
        endpoint.DisplayText = "Main number";
        endpoint.AddressType = OmnichannelAddressTypes.PhoneNumber;
        endpoint.Channel = OmnichannelConstants.Channels.Sms;
        endpoint.Capabilities = [OmnichannelConstants.Channels.Sms];
        endpoint.Value = "+13055550100";
        await endpoints.CreateAsync(endpoint);

        var broadcasts = services.GetRequiredService<IMessagingBroadcastManager>();
        var broadcast = await broadcasts.NewAsync();
        broadcast.ItemId = ids.GenerateUniqueId();
        broadcast.Name = BroadcastName;
        broadcast.Channel = OmnichannelConstants.Channels.Sms;
        broadcast.ServiceAddress = endpoint.Value;
        broadcast.Body = "Ten percent off this week.";
        broadcast.Recipients = ["+13055550101", "+13055550102", "+13055550103"];
        broadcast.Status = MessagingBroadcastStatus.Draft;
        await broadcasts.CreateAsync(broadcast);

        var loads = services.GetRequiredService<ICatalogManager<OmnichannelActivityBatch>>();
        var load = await loads.NewAsync();
        load.DisplayText = "Spring calls";
        load.Source = ActivitySources.Manual;
        load.SubjectContentType = "Subject";
        load.ContactContentType = "Contact";
        await loads.CreateAsync(load);
    }

    private static Task RunAsync(IServiceProvider services)
        => services.GetRequiredService<ResumableSteps>().RunPendingAsync(services.GetServices<IResumableStep>(), NullLogger.Instance);

    private static ILocator Submit(SitePage page, string name)
        => page.Page.Locator(".action-bar-bottom").GetByRole(AriaRole.Button, new() { Name = name, Exact = true });

    private static async Task CheckAsync(SitePage page, string name)
    {
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await page.ScreenshotAsync(name);
        PageAssert.NoFindings(name, page, await page.CheckAccessibilityAsync(), await page.CheckUxAsync(), _upstreamFindings);
    }
}
