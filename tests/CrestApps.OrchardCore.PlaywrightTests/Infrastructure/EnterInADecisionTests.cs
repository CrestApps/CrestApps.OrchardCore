using System.Globalization;
using CrestApps.OrchardCore.Calendars.Models;
using CrestApps.OrchardCore.Calendars.Services;
using CrestApps.OrchardCore.Marketing.Models;
using CrestApps.OrchardCore.Marketing.Services;
using CrestApps.OrchardCore.Scheduling.Models;
using CrestApps.OrchardCore.Scheduling.Services;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.PlaywrightTests.Infrastructure;

/// <summary>
/// Enter in a field presses the first submit button of the field's form. That button confirmed or canceled an
/// appointment, accepted an invitation and sent a campaign's test message. Enter does what the field is for now, each of
/// those buttons does its work only when it is pressed itself, and a note of several lines is shown as it was written.
/// </summary>
public sealed class EnterInADecisionTests : IClassFixture<EnterInADecisionSite>
{
    private const string Note = "Not in the week of the stock count.\nAsk again for March.";

    // The code editor of the e-mail's body (Monaco) keeps the focus in a text area of its own that shows none.
    private static readonly string[] _codeEditor = ["focus-visible: textarea \"<p>Hello"];

    private readonly EnterInADecisionSite _site;

    public EnterInADecisionTests(EnterInADecisionSite site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task TheReasonOfAnAppointment_TakesSeveralLines_AndOnlyItsButtonCancels(string viewportName)
    {
        // Arrange
        await using var page = await _site.OpenAsync(viewportName);
        var id = await _site.AddAppointmentAsync();
        var reason = page.Page.Locator("[name='reason']");

        await page.GotoAsync($"Admin/scheduling/appointments/{id}");
        await CheckAsync(page, "appointment");

        // Act
        await reason.FillAsync("Asked for another day.");
        await reason.PressAsync("Enter");
        await reason.PressSequentiallyAsync("Will call back.");

        // Assert
        await Assertions.Expect(reason).ToHaveValueAsync("Asked for another day.\nWill call back.");
        Assert.Equal(AppointmentStatus.Requested, (await FindAppointmentAsync(id)).Status);

        // Act
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Cancel appointment" }).ClickAsync();

        // Assert
        await Assertions.Expect(Said(page, "The appointment has been updated.")).ToBeVisibleAsync();
        var canceled = await FindAppointmentAsync(id);
        Assert.Equal((AppointmentStatus.Cancelled, "Asked for another day.\nWill call back."), (canceled.Status, canceled.CancelReason.ReplaceLineEndings("\n")));
        Assert.Empty(page.Problems);
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task ANewTimeOfAnAppointment_IsTakenByEnter_AndDecidesNothing(string viewportName)
    {
        // Arrange
        await using var page = await _site.OpenAsync(viewportName);
        var id = await _site.AddAppointmentAsync();
        var before = await FindAppointmentAsync(id);

        await page.GotoAsync($"Admin/scheduling/appointments/{id}");

        // Act: Enter in the day, with a time of the old day still chosen.
        await ShowNextDayAsync(page);

        // Assert
        Assert.Equal((before.Status, before.StartUtc), await StateAsync(id));

        // Act
        await ChooseLastTimeAsync(page);

        // Assert
        await Assertions.Expect(Said(page, "The appointment has been updated.")).ToBeVisibleAsync();
        var (status, start) = await StateAsync(id);
        Assert.Equal(AppointmentStatus.Requested, status);
        Assert.True(start > before.StartUtc.AddDays(1));
        Assert.Empty(page.Problems);
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task ACustomersNewTime_IsTakenByEnter_AndDoesNotCancelTheAppointment(string viewportName)
    {
        // Arrange
        await using var customer = await _site.OpenAsVisitorAsync(viewportName);
        await _site.EnableSelfServiceAsync();
        var id = await _site.AddAppointmentAsync();
        var before = await FindAppointmentAsync(id);
        var questions = new List<string>();

        customer.Page.Dialog += async (_, dialog) =>
        {
            questions.Add(dialog.Message);
            await dialog.AcceptAsync();
        };
        await customer.GotoAsync($"book/manage/{id}/{before.ManageToken}");
        await CheckAsync(customer, "appointment-of-a-customer");

        // Act
        await ShowNextDayAsync(customer);

        // Assert
        Assert.Equal((before.Status, before.StartUtc), await StateAsync(id));

        // Act
        await ChooseLastTimeAsync(customer);

        // Assert
        await Assertions.Expect(customer.Page.Locator(".alert-info")).ToContainTextAsync("Your appointment has been updated.");
        var (status, start) = await StateAsync(id);
        Assert.Equal(AppointmentStatus.Requested, status);
        Assert.True(start > before.StartUtc.AddDays(1));
        Assert.Empty(questions);

        // Act: the button still cancels, after its question.
        await customer.Page.GetByRole(AriaRole.Button, new() { Name = "Cancel my appointment" }).ClickAsync();
        await customer.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        // Assert
        Assert.Equal(AppointmentStatus.Cancelled, (await StateAsync(id)).Status);
        Assert.Equal("Cancel your appointment?", Assert.Single(questions));
        Assert.Empty(customer.Problems);
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task AnEvent_IsSavedByEnter_AndItsInvitationIsAnsweredOnlyFromItsButtons(string viewportName)
    {
        // Arrange
        await using var page = await _site.OpenAsync(viewportName);
        var id = await _site.AddInvitationAsync();
        var title = page.Page.Locator("[name='CalendarEvent.Title']");

        await page.GotoAsync($"Admin/calendar/events/edit/{id}");
        await CheckAsync(page, "event-with-an-invitation");

        // Act
        await title.FillAsync("Stock count, both floors");
        await title.PressAsync("Enter");
        await page.Page.WaitForURLAsync(url => !url.Contains("/events/", StringComparison.OrdinalIgnoreCase));

        // The calendar loads its events after the page. Left before that, the request counts as failed.
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        // Assert
        Assert.Equal(("Stock count, both floors", CalendarAttendeeResponse.NeedsAction), await EventAsync(id));

        // Act
        await page.GotoAsync($"Admin/calendar/events/edit/{id}");
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Maybe" }).ClickAsync();
        await page.Page.WaitForURLAsync(url => !url.Contains("/events/", StringComparison.OrdinalIgnoreCase));

        // Assert
        Assert.Equal(("Stock count, both floors", CalendarAttendeeResponse.Tentative), await EventAsync(id));
        Assert.Empty(page.Problems);
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task AnEventInTheCalendarsDialog_IsSavedByEnter_AndItsInvitationIsAnsweredOnlyFromItsButtons(string viewportName)
    {
        // Arrange
        await using var page = await _site.OpenAsync(viewportName);
        var (before, after) = ($"Inventory on the {viewportName}", $"Inventory on both floors, {viewportName}");
        var id = await _site.AddInvitationAsync(before, page.Viewport.IsMobile ? 14 : 17);
        var dialog = page.Page.Locator(".modal.show");
        var title = dialog.Locator("[name='CalendarEvent.Title']");
        var day = DateTime.UtcNow.Date.AddDays(3).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        async Task OpenDialogAsync(string name)
        {
            await page.GotoAsync($"Admin/calendar?date={day}");
            await page.Page.Locator("main").GetByText(name).First.ClickAsync();
            await page.Page.Locator("[data-event-edit]").ClickAsync();
            await Assertions.Expect(title).ToHaveValueAsync(name);

            // Bootstrap doesn't close a dialog that is still fading in.
            await page.Page.EvaluateAsync("() => Promise.allSettled(document.getAnimations().map(animation => animation.finished))");
        }

        await OpenDialogAsync(before);

        // Act
        await title.FillAsync(after);
        await title.PressAsync("Enter");

        // Assert
        await Assertions.Expect(dialog).ToHaveCountAsync(0);
        await Assertions.Expect(page.Page.Locator("main").GetByText(after).First).ToBeVisibleAsync();
        Assert.Equal((after, CalendarAttendeeResponse.NeedsAction), await EventAsync(id));

        // Act
        await OpenDialogAsync(after);
        await page.ScreenshotAsync("event-with-an-invitation-dialog");
        await dialog.GetByRole(AriaRole.Button, new() { Name = "Decline" }).ClickAsync();

        // Assert
        await Assertions.Expect(dialog).ToHaveCountAsync(0);
        Assert.Equal((after, CalendarAttendeeResponse.Declined), await EventAsync(id));
        Assert.Empty(page.Problems);
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task ACampaign_IsNeverSentByEnter_WhichSavesTheDraft_OrSendsTheTestFromItsAddress(string viewportName)
    {
        // Arrange
        await using var page = await _site.OpenAsync(viewportName);
        var id = await _site.AddCampaignAsync();
        var subject = page.Page.Locator("[name='Subject']");
        var address = page.Page.Locator("[name='TestEmail']");

        await page.GotoAsync($"Admin/marketing/campaigns/edit/{id}");
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Send a test" }).ClickAsync();
        await CheckAsync(page, "campaign", _codeEditor);

        // Act
        await address.FillAsync("jordan@example.com");
        await subject.FillAsync("Our spring range");
        await subject.PressAsync("Enter");

        // Assert: saved, neither tested nor sent.
        await Assertions.Expect(Said(page, "The campaign was saved as a draft.")).ToBeVisibleAsync();
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        Assert.Equal(("Our spring range", CampaignStatus.Draft), await CampaignAsync(id));

        foreach (var field in new[] { "Name", "ScheduledLocal" })
        {
            // Act
            await page.GotoAsync($"Admin/marketing/campaigns/edit/{id}");
            await page.Page.Locator($"[name='{field}']").PressAsync("Enter");

            // Assert
            await Assertions.Expect(Said(page, "The campaign was saved as a draft.")).ToBeVisibleAsync();
            await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
            Assert.Equal(("Our spring range", CampaignStatus.Draft), await CampaignAsync(id));
        }

        // Act
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Send a test" }).ClickAsync();
        await address.FillAsync("jordan@example.com");
        await address.PressAsync("Enter");

        // Assert
        await Assertions.Expect(Said(page, "A test was emailed to jordan@example.com.")).ToBeVisibleAsync();
        Assert.Equal(("Our spring range", CampaignStatus.Draft), await CampaignAsync(id));
        Assert.Empty(page.Problems);
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task ANoteOfTwoLines_IsShownOnTwoLines(string viewportName)
    {
        // Arrange
        await using var page = await _site.OpenAsync(viewportName);
        var pages = new Dictionary<string, string>
        {
            ["time-off"] = $"Admin/workforce/time-off/requests/{await _site.AddDeclinedTimeOffAsync()}",
            ["my-time-off"] = "Admin/my-work/time-off",
            ["approval"] = $"Admin/approvals/decide/{await _site.AddRejectedApprovalAsync()}",
            ["order"] = $"Admin/orders/{await _site.AddRejectedOrderAsync()}",
            ["pay-run"] = $"Admin/payroll/pay-runs/{await _site.AddRejectedPayRunAsync()}",
        };

        foreach (var (name, path) in pages)
        {
            // Act: a page about pay asks for the password first.
            await page.GotoAsync(path);

            if (page.Page.Url.Contains("/confirm-password", StringComparison.OrdinalIgnoreCase))
            {
                await page.Page.Locator("input[type='password']").FillAsync(TestSiteLogin.Password);
                await page.Page.Locator("input[type='password']").PressAsync("Enter");
                await page.Page.WaitForURLAsync(url => !url.Contains("/confirm-password", StringComparison.OrdinalIgnoreCase));
                await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
            }

            // Assert
            var shown = await page.Page.GetByText("Ask again for March.").First.InnerTextAsync();

            Assert.True(shown.Contains(Note, StringComparison.Ordinal), $"{name} shows '{shown}'.");
            await page.ScreenshotAsync($"note-{name}");
        }

        Assert.Empty(page.Problems);
    }

    private static ILocator Said(SitePage page, string message)
        => page.Page.GetByText(message).First;

    // The day changes the times by itself as soon as it is whole. Without that, as in a browser without scripts or before the
    // page is there again, Enter in the day shows them, and never takes the time that was chosen on the old day.
    private static async Task ShowNextDayAsync(SitePage page)
    {
        var day = page.Page.Locator("input[type='date']");
        var next = DateOnly.ParseExact(await day.InputValueAsync(), "yyyy-MM-dd", CultureInfo.InvariantCulture).AddDays(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        await page.Page.Locator("input[name='start']").First.CheckAsync(new() { Force = true });
        await day.EvaluateAsync("field => field.onchange = null");
        await day.FillAsync(next);
        await day.PressAsync("Enter");
        await Assertions.Expect(page.Page.GetByText($"Move to another time on {next}")).ToBeVisibleAsync();
        await Assertions.Expect(page.Page.Locator("input[name='start']:checked")).ToHaveCountAsync(0);
    }

    // With the keyboard only: the arrow keys choose a time, and Enter takes it.
    private static async Task ChooseLastTimeAsync(SitePage page)
    {
        await page.Page.Locator("input[name='start']").First.FocusAsync();
        await page.Page.Keyboard.PressAsync("ArrowUp");
        await Assertions.Expect(page.Page.Locator("input[name='start']").Last).ToBeCheckedAsync();
        await page.Page.Keyboard.PressAsync("Enter");
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
    }

    private static async Task CheckAsync(SitePage page, string name, IEnumerable<string> upstreamFindings = null)
    {
        var accessibility = await page.CheckAccessibilityAsync();
        var ux = await page.CheckUxAsync();
        await page.ScreenshotAsync(name);

        PageAssert.NoFindings(name, page, accessibility, ux, upstreamFindings);
    }

    private Task<Appointment> FindAppointmentAsync(string id)
        => _site.InTenantAsync(services => services.GetRequiredService<IAppointmentService>().FindByIdAsync(id));

    private async Task<(AppointmentStatus Status, DateTime StartUtc)> StateAsync(string id)
    {
        var appointment = await FindAppointmentAsync(id);

        return (appointment.Status, appointment.StartUtc);
    }

    private Task<(string Title, CalendarAttendeeResponse Response)> EventAsync(string id)
        => _site.InTenantAsync(async services =>
        {
            var calendarEvent = await services.GetRequiredService<ICalendarEventManager>().FindByIdAsync(id);

            return (calendarEvent.Title, calendarEvent.Attendees.Single().Response);
        });

    private Task<(string Subject, CampaignStatus Status)> CampaignAsync(string id)
        => _site.InTenantAsync(async services =>
        {
            var campaign = await services.GetRequiredService<ICampaignStore>().FindByIdAsync(id);

            return (campaign.Subject, campaign.Status);
        });
}
