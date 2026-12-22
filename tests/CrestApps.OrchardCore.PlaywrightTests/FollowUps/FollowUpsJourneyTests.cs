using CrestApps.OrchardCore.FollowUps.Core.Services;
using CrestApps.OrchardCore.FollowUps.Models;
using CrestApps.OrchardCore.FollowUps.Services;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.Environment.Shell;
using OrchardCore.Users.Models;
using OrchardCore.Users.Services;
using YesSql;

namespace CrestApps.OrchardCore.PlaywrightTests.FollowUps;

/// <summary>
/// The Follow-ups journey: an administrator changes a kind's schedule in the settings, a follow-up starts on it, and they
/// find it in the list, read its steps, pause it, resume it and cancel it. They also see which overdue step was skipped,
/// are warned about a send window that never opens, and cancel the follow-up of a deleted record.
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
        await ScheduleAsync(JourneyFollowUps.Kind, number, DateTime.UtcNow);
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
        await Expect(followUp.GetByText("Paused by admin")).ToBeVisibleAsync();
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

    [Theory]
    [InlineData("desktop")]
    [InlineData("phone")]
    public async Task Administrator_SeesASkippedStep_AndIsWarnedAboutASendWindowThatNeverOpens(string viewportName)
    {
        // Arrange: a follow-up that started six days ago, so its first two steps are overdue together.
        await using var page = await _site.OpenAsync(Viewport.Named(viewportName));

        if (_site.Host is null)
        {
            Assert.Skip("The journey runs the follow-ups queue of the hosted site.");
        }

        var number = $"R-{viewportName}";
        await ScheduleAsync(JourneyFollowUps.RenewalKind, number, DateTime.UtcNow.AddDays(-6));

        // Act
        await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, services => services.GetRequiredService<FollowUpProcessor>().RunDueAsync());
        await page.GotoAsync($"Admin/follow-ups?kind={JourneyFollowUps.RenewalKind}");
        await page.Page.GetByRole(AriaRole.Link, new PageGetByRoleOptions { Name = $"Proposal {number} for Contoso" }).ClickAsync();
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        var timelineUrl = page.Page.Url;

        // Assert: only the later one went out.
        var followUp = page.Page.Locator(".follow-up").First;
        await Expect(followUp.Locator(".follow-up-step").Nth(0)).ToHaveAttributeAsync("data-status", "Skipped");
        await Expect(followUp.Locator(".follow-up-step").Nth(1)).ToHaveAttributeAsync("data-status", "Sent");
        await Expect(followUp.GetByText("Scheduled by admin")).ToBeVisibleAsync();
        await Expect(followUp.Locator(".follow-up-never-open")).ToHaveCountAsync(0);
        await CheckAsync(page, "follow-ups-timeline-skipped");

        // Act: business hours that are never open during the send window.
        await SaveRenewalHoursAsync(page, JourneyFollowUps.NightDesk, "17:00");

        try
        {
            // Assert: saved, with a warning there and on the follow-up that waits.
            await Expect(page.Page.Locator(".follow-up-never-open")).ToHaveCountAsync(1);
            await Expect(page.Page.GetByText("The send window is never open")).ToBeVisibleAsync();
            await CheckAsync(page, "follow-ups-settings-never-open", _message);
            await page.Page.GotoAsync(timelineUrl);
            await Expect(followUp.Locator(".follow-up-never-open")).ToBeVisibleAsync();
            await CheckAsync(page, "follow-ups-timeline-never-open");
        }
        finally
        {
            await SaveRenewalHoursAsync(page, string.Empty, string.Empty);
        }

        await page.Page.GotoAsync(timelineUrl);
        await Expect(followUp.Locator(".follow-up-never-open")).ToHaveCountAsync(0);
    }

    [Theory]
    [InlineData("desktop")]
    [InlineData("phone")]
    public async Task Administrator_CancelsTheFollowUpOfADeletedRecord(string viewportName)
    {
        // Arrange: the proposal no longer exists, so its title and who may see it are gone too.
        await using var page = await _site.OpenAsync(Viewport.Named(viewportName));

        if (_site.Host is null)
        {
            Assert.Skip("The journey schedules a follow-up of a test kind on the hosted site.");
        }

        var number = $"{JourneyFollowUps.DeletedPrefix}{viewportName}";
        await ScheduleAsync(JourneyFollowUps.Kind, number, DateTime.UtcNow);

        // Act
        await page.GotoAsync("Admin/follow-ups");
        await Expect(page.Page.GetByText("the record was deleted").First).ToBeVisibleAsync();
        await CheckAsync(page, "follow-ups-list-deleted", _filterFocus);
        await page.Page.GetByRole(AriaRole.Link, new PageGetByRoleOptions { Name = $"{JourneyFollowUps.RecordKind}:{number}" }).ClickAsync();
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        // Assert: it can only be canceled.
        var followUp = page.Page.Locator(".follow-up").First;
        await Expect(page.Page.GetByText("This record was deleted.")).ToBeVisibleAsync();
        await Expect(followUp.GetByRole(AriaRole.Link, new LocatorGetByRoleOptions { Name = "Pause" })).ToHaveCountAsync(0);
        await CheckAsync(page, "follow-ups-timeline-deleted");

        // Act
        await followUp.GetByRole(AriaRole.Link, new LocatorGetByRoleOptions { Name = "Cancel" }).ClickAsync();
        await page.Page.Locator(".modal.show").GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Cancel follow-up" }).ClickAsync();

        // Assert
        await Expect(followUp).ToHaveAttributeAsync("data-state", "Canceled");
    }

    private static async Task SaveRenewalHoursAsync(SitePage page, string hoursScheduleId, string sendUntil)
    {
        const string prefix = "ISite.FollowUpSettings." + JourneyFollowUps.RenewalKind + ".";

        await page.GotoAsync("Admin/Settings/followUps");
        await page.Page.Locator($"[name='{prefix}SendUntil']").FillAsync(sendUntil);

        // The select picker hides the select it is made of.
        await page.Page.Locator($"select[name='{prefix}HoursScheduleId']").SelectOptionAsync(hoursScheduleId, new LocatorSelectOptionOptions { Force = true });
        await SaveAsync(page);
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

    private Task ScheduleAsync(string kind, string number, DateTime anchorUtc)
        => _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            await services.GetRequiredService<IFollowUpService>().ScheduleAsync(new FollowUpRequest
            {
                Kind = kind,
                Subject = new RecordRef(JourneyFollowUps.RecordKind, number),
                AnchorUtc = anchorUtc,
                CreatedBy = (await services.GetRequiredService<IUserService>().GetUserAsync(TestSiteLogin.UserName) as User)?.UserId,
            });

            await services.GetRequiredService<ISession>().SaveChangesAsync();
        });
}
