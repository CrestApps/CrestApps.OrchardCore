using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.PlaywrightTests.Omnichannel;

/// <summary>
/// The activities of a contact read on a phone as on a desktop: the actions of a row don't cover its text, and its title
/// isn't broken inside a word.
/// </summary>
public sealed class ActivityListJourneyTests
{
    private const string StarterRecipe = "OmnichannelCrmStarter";

    private readonly SiteFixture _site;

    public ActivityListJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task Staff_ReadTheActivitiesOfAContact_BesideOrAboveTheirActions(string viewportName)
    {
        // Arrange
        if (_site.Host is null)
        {
            Assert.Skip("The journey sets up a site of its own in the hosted site.");
        }

        var tenant = await _site.Host.CreateTenantAsync(OrchardTestHost.BlankRecipe, OmnichannelConstants.Features.Crm);
        await _site.Host.InTenantAsync(tenant.Name, services => OrchardTestHost.RunHarvestedRecipeAsync(services, StarterRecipe));
        var contactId = await AddContactWithActivityAsync(tenant);

        await using var page = await _site.OpenAsync(tenant.BaseAddress, Viewport.Named(viewportName));
        await page.SignInAsync(TestSiteLogin.UserName, TestSiteLogin.Password);

        // Act
        await page.GotoAsync("Admin/omnichannel/activities/" + contactId);

        // Assert
        var row = page.Page.Locator(".admin-list li").Filter(new() { HasText = "Ask about the spring order" });
        var edit = row.GetByRole(AriaRole.Link, new() { Name = "Edit" });

        await Assertions.Expect(edit).ToBeVisibleAsync();

        var actions = await edit.BoundingBoxAsync();

        foreach (var text in await row.Locator(".badge, .title a").AllAsync())
        {
            var bounds = await text.BoundingBoxAsync();
            var apart = bounds.X + bounds.Width <= actions.X || bounds.Y + bounds.Height <= actions.Y || bounds.Y >= actions.Y + actions.Height;

            Assert.True(apart, $"The row's actions cover '{await text.InnerTextAsync()}'.");
        }

        await page.ScreenshotAsync("contact-activities");
        PageAssert.NoFindings("contact-activities", page, await page.CheckAccessibilityAsync(), await page.CheckUxAsync());
    }

    private Task<string> AddContactWithActivityAsync(TestTenant tenant)
        => _site.Host.InTenantAsync(tenant.Name, async services =>
        {
            var contentManager = services.GetRequiredService<IContentManager>();
            var contact = await contentManager.NewAsync("Contact");

            contact.DisplayText = "Dana Reyes";
            await contentManager.CreateAsync(contact, VersionOptions.Published);

            await services.GetRequiredService<IOmnichannelActivityManager>().CreateAsync(new OmnichannelActivity
            {
                ItemId = "activity-" + contact.ContentItemId,
                Channel = OmnichannelConstants.Channels.Phone,
                ContactContentItemId = contact.ContentItemId,
                ContactContentType = contact.ContentType,
                SubjectContentType = "SalesOpportunity",
                Instructions = "Ask about the spring order",
                ScheduledUtc = DateTime.UtcNow.AddDays(1),
                CreatedUtc = DateTime.UtcNow,
                Status = ActivityStatus.NotStated,
            }, TestContext.Current.CancellationToken);

            return contact.ContentItemId;
        });
}
