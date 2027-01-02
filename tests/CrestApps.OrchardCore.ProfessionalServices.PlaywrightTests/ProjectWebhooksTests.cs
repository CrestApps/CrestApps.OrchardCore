using System.Text.RegularExpressions;
using CrestApps.OrchardCore.ProfessionalServices.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Projects.Api;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.ProfessionalServices.PlaywrightTests;

/// <summary>
/// The <c>project.*</c> webhooks in the browser: the administrator adds a webhook and finds every project event under
/// Projects, picks the project ones, adds a project on the Projects page, and sees the <c>project.created</c> delivery on
/// the webhook's deliveries page.
/// </summary>
public sealed partial class ProjectWebhooksTests
{
    private static readonly string[] _events =
    [
        ProjectWebhookEvents.Created,
        ProjectWebhookEvents.StatusChanged,
        ProjectWebhookEvents.TaskStatusChanged,
        ProjectWebhookEvents.TaskRescheduled,
        ProjectWebhookEvents.MilestoneAchieved,
        ProjectWebhookEvents.BudgetThresholdReached,
        ProjectWebhookEvents.ChangeOrderApproved,
        ProjectWebhookEvents.Closed,
    ];

    private readonly ProfessionalServicesSiteFixture _site;

    public ProjectWebhooksTests(ProfessionalServicesSiteFixture site)
    {
        _site = site;
    }

    [Fact]
    public async Task AWebhookOfProjectEvents_GetsTheProjectCreatedOnThePage()
    {
        _site.SkipWhenUnavailable();

        await using var context = await _site.Browser.NewContextAsync(new BrowserNewContextOptions { BaseURL = _site.SiteUrl.ToString() });
        var page = await context.NewPageAsync();
        var name = "Webhook project " + Guid.NewGuid().ToString("n")[..6];

        await SignInAsync(page, _site.UserName, _site.Password);

        // Act 1: a webhook of every project event.
        var create = await page.GotoAsync("Admin/webhooks/Create");
        Assert.True(create?.Ok, $"The webhook editor answered {create?.Status}: {await page.Locator("body").InnerTextAsync()}");
        var editor = await page.Locator("body").InnerTextAsync();

        await page.Locator("input[name='Name']").FillAsync("Project events " + name);
        await page.Locator("input[name='Url']").FillAsync("https://hooks.example.com/projects");

        foreach (var eventName in _events)
        {
            await page.Locator($"#event-{eventName.Replace('.', '-')}").CheckAsync();
        }

        await page.Locator(".action-bar-bottom button:has-text('Save')").ClickAsync();
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        var webhookId = WebhookIdPattern().Match(page.Url).Groups["id"].Value;

        // Act 2: a project, on the Projects page.
        await page.GotoAsync("Admin/projects/create");
        await page.Locator("input[name$='Name']").First.FillAsync(name);
        await page.Locator(".action-bar-bottom button:has-text('Save')").ClickAsync();
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        var project = await page.Locator("body").InnerTextAsync();

        // Act 3: the webhook's deliveries.
        var deliveries = await page.GotoAsync($"Admin/webhooks/Deliveries/{webhookId}");
        var sent = await page.Locator("body").InnerTextAsync();

        // Assert
        Assert.Contains("Projects", editor, StringComparison.Ordinal);
        Assert.All(_events, eventName => Assert.Contains(eventName, editor, StringComparison.Ordinal));
        Assert.False(string.IsNullOrEmpty(webhookId), $"The webhook wasn't saved: {page.Url}");
        Assert.Contains(name, project, StringComparison.Ordinal);
        Assert.True(deliveries?.Ok, $"The deliveries answered {deliveries?.Status}.");
        Assert.Contains(ProjectWebhookEvents.Created, sent, StringComparison.Ordinal);
    }

    private static async Task SignInAsync(IPage page, string userName, string password)
    {
        await page.GotoAsync("Login");
        await page.Locator("input[name='LoginForm.UserName']").FillAsync(userName);
        await page.Locator("input[name='LoginForm.Password']").FillAsync(password);
        await page.Locator("form:has(input[name='LoginForm.UserName']) button[type='submit']").First.ClickAsync();
        await page.WaitForURLAsync(url => !url.Contains("/Login", StringComparison.OrdinalIgnoreCase));
    }

    [GeneratedRegex("/webhooks/Edit/(?<id>[^/?#]+)", RegexOptions.IgnoreCase)]
    private static partial Regex WebhookIdPattern();
}
