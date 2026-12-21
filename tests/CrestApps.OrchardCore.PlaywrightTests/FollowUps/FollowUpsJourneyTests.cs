using CrestApps.OrchardCore.FollowUps.Models;
using CrestApps.OrchardCore.FollowUps.Services;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.Environment.Shell;
using YesSql;

namespace CrestApps.OrchardCore.PlaywrightTests.FollowUps;

/// <summary>
/// The Follow-ups journey: an administrator changes a kind's schedule in the settings, a follow-up starts on it, and they
/// find it in the list, read its steps, pause it, resume it and cancel it.
/// </summary>
public sealed class FollowUpsJourneyTests
{
    private const string KindPrefix = "ISite.FollowUpSettings." + JourneyFollowUps.Kind + ".";

    // The list's filters are Orchard Core's select picker, as on its own Content items list: its style sheet takes the
    // focus outline of the buttons away and the admin theme's takes the shadow that replaces it.
    private static readonly string[] _filterFocus =
    [
        "focus-visible: button \"All kinds\":",
        "focus-visible: button \"Open\":",
        "focus-visible: button \"Any time\":",
    ];

    // The close button of Orchard Core's message, shown after an action.
    private static readonly string[] _message = ["target-size: button.btn-close.btn-close-white:"];

    private readonly SiteFixture _site;

    public FollowUpsJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string, string> Viewports => new()
    {
        { Viewport.Desktop.Name, "3, 7, 14" },
        { Viewport.Phone.Name, "4h, 4, 9" },
    };

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task Administrator_SetsASchedule_ThenPausesResumesAndCancelsAFollowUp(string viewportName, string schedule)
    {
        // Arrange
        await using var page = await _site.OpenAsync(Viewport.Named(viewportName));

        if (_site.Host is null)
        {
            Assert.Skip("The journey schedules a follow-up of a test kind on the hosted site.");
        }

        var number = $"P-{viewportName}";

        // Act: a schedule that can't be read is refused, with the reason beside the field.
        await page.GotoAsync("Admin/Settings/followUps");
        await Expect(page.Page.GetByText("Proposal follow-up").First).ToBeVisibleAsync();
        await CheckAsync(page, "follow-ups-settings");
        await page.Page.Locator(Field("Schedule")).FillAsync("two days");
        await SaveAsync(page);
        await Expect(page.Page.GetByText("Write the schedule as days after the start").First).ToBeVisibleAsync();
        await CheckAsync(page, "follow-ups-settings-error");

        // Act: a schedule that can is kept.
        await page.Page.Locator(Field("Schedule")).FillAsync(schedule);
        await page.Page.Locator(Field("SendFrom")).FillAsync("08:30");
        await SaveAsync(page);
        await page.GotoAsync("Admin/Settings/followUps");

        // Assert
        await Expect(page.Page.Locator(Field("Schedule"))).ToHaveValueAsync(schedule);
        await Expect(page.Page.Locator(Field("SendFrom"))).ToHaveValueAsync("08:30");

        // Act: a follow-up starts on the new schedule and is found in the list.
        await ScheduleAsync(number);
        await page.GotoAsync("Admin/follow-ups");
        await CheckAsync(page, "follow-ups-list", _filterFocus);
        await page.Page.GetByRole(AriaRole.Link, new PageGetByRoleOptions { Name = $"Proposal {number} for Contoso" }).ClickAsync();
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        // Assert: its steps are the schedule's.
        var followUp = page.Page.Locator(".follow-up").First;
        await Expect(followUp).ToHaveAttributeAsync("data-state", "Active");
        await Expect(followUp.Locator(".follow-up-step")).ToHaveCountAsync(3);
        await CheckAsync(page, "follow-ups-timeline");

        // Act and assert: paused.
        await followUp.GetByRole(AriaRole.Link, new LocatorGetByRoleOptions { Name = "Pause" }).ClickAsync();
        await Expect(followUp).ToHaveAttributeAsync("data-state", "Paused");
        await Expect(followUp.GetByText("On hold")).ToBeVisibleAsync();
        await CheckAsync(page, "follow-ups-timeline-paused", _message);

        await page.GotoAsync("Admin/follow-ups?state=Paused");
        await Expect(page.Page.GetByText($"Proposal {number} for Contoso").First).ToBeVisibleAsync();
        await page.Page.GetByRole(AriaRole.Link, new PageGetByRoleOptions { Name = $"Proposal {number} for Contoso" }).ClickAsync();

        // Act and assert: resumed.
        await followUp.GetByRole(AriaRole.Link, new LocatorGetByRoleOptions { Name = "Resume" }).ClickAsync();
        await Expect(followUp).ToHaveAttributeAsync("data-state", "Active");

        // Act and assert: canceled, after a confirmation.
        await followUp.GetByRole(AriaRole.Link, new LocatorGetByRoleOptions { Name = "Cancel" }).ClickAsync();
        var confirm = page.Page.Locator(".modal.show");
        await Expect(confirm.GetByText("Cancel this follow-up?")).ToBeVisibleAsync();
        await page.ScreenshotAsync("follow-ups-cancel-dialog");
        await confirm.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Cancel follow-up" }).ClickAsync();
        await Expect(followUp).ToHaveAttributeAsync("data-state", "Canceled");
        await CheckAsync(page, "follow-ups-timeline-canceled", _message);
    }

    private static ILocatorAssertions Expect(ILocator locator)
        => Assertions.Expect(locator);

    private static string Field(string name)
        => $"[name='{KindPrefix}{name}']";

    private static async Task SaveAsync(SitePage page)
    {
        await page.Page.Locator(".action-bar-bottom button[type='submit'], .action-bar-bottom button.save").First.ClickAsync();
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
    }

    private static async Task CheckAsync(SitePage page, string name, IEnumerable<string> upstreamFindings = null)
    {
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await page.ScreenshotAsync(name);
        PageAssert.NoFindings(name, page, await page.CheckAccessibilityAsync(), await page.CheckUxAsync(), upstreamFindings);
    }

    private Task ScheduleAsync(string number)
        => _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            await services.GetRequiredService<IFollowUpService>().ScheduleAsync(new FollowUpRequest
            {
                Kind = JourneyFollowUps.Kind,
                Subject = new RecordRef(JourneyFollowUps.RecordKind, number),
                AnchorUtc = DateTime.UtcNow,
            });

            await services.GetRequiredService<ISession>().SaveChangesAsync();
        });
}
