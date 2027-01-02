using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Outreach.Core.Services;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Extensions.DependencyInjection;
using MimeKit;
using static Microsoft.Playwright.Assertions;

namespace CrestApps.OrchardCore.PlaywrightTests.Learning;

/// <summary>
/// A training manager invites the people by email after a move, and somebody who got the email follows its button.
/// </summary>
public sealed class MoodleInvitationJourneyTests
{
    private readonly SiteFixture _site;

    public MoodleInvitationJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task People_AreInvited_AfterTheMove(string viewportName)
    {
        await using var journey = await MoodleJourney.StartAsync(_site, viewportName, OrchardCoreFeatureIds.EmailSmtp, OrchardCoreFeatureIds.UsersResetPassword);
        var page = journey.Page.Page;

        await journey.Page.GotoAsync("Admin/learning/moodle/new");
        await journey.UploadAsync("FORK-1");
        var move = page.Url;
        await Expect(page.GetByText("5. Invitations")).ToHaveCountAsync(0);
        await journey.ClickAsync("Answer the questions");
        await journey.AnswerAsync();
        await journey.ClickAsync("Start run");
        await journey.ConfirmAsync();
        await journey.WaitForRunAsync();

        // Act 1: the site can't send yet, and says what is missing.
        await page.GotoAsync(move);
        await journey.ClickAsync("Invite people");
        await Expect(page.GetByText("need the address of this site")).ToBeVisibleAsync();
        await Expect(page.GetByRole(Microsoft.Playwright.AriaRole.Button, new() { Name = "Send invitations" })).ToBeDisabledAsync();
        await journey.CheckAsync("moodle-invitations-not-ready");
        await SetUpAsync(journey);
        await page.ReloadAsync();

        // Act 2: a mistake, then a test.
        await page.GetByLabel("People an hour").EvaluateAsync("field => { field.removeAttribute('max'); field.value = 5000; }");
        await journey.ClickAsync("Send invitations");
        await Expect(page.Locator(".validation-summary-errors")).ToContainTextAsync("Choose between 1 and 1200 people an hour.");
        await journey.CheckAsync("moodle-invitations-mistake");
        await page.GetByLabel("People an hour").FillAsync("1200");
        await page.GetByLabel("Subject").FillAsync("Your courses have moved");
        await journey.ClickAsync("Send a test to me");
        await Expect(page.GetByText("Nobody else got it.")).ToBeVisibleAsync();
        Assert.Equal("Your courses have moved", Assert.Single(ReadOutbox(journey)).Subject);
        await journey.CheckAsync("moodle-invitations-new");

        // Act 3: everybody the move brought gets it.
        await journey.ClickAsync("Send invitations");
        await Expect(page.GetByText("The invitations are being sent.")).ToBeVisibleAsync();
        await Expect(page.GetByText("Planned", new() { Exact = true })).ToBeVisibleAsync();
        await journey.CheckAsync("moodle-invitations-planned");
        await _site.Host.InTenantAsync(journey.Tenant.Name, services => services.GetRequiredService<OutreachBatchProcessor>().ProcessDueAsync(10, TestContext.Current.CancellationToken));
        await page.ReloadAsync();
        await Expect(page.GetByText("Sent", new() { Exact = true })).ToBeVisibleAsync();
        await journey.CheckAsync("moodle-invitations-sent");

        var invitations = ReadOutbox(journey).Skip(1).ToList();

        Assert.NotEmpty(invitations);
        Assert.Equal(invitations.Count, invitations.Select(mail => mail.To.ToString()).Distinct(StringComparer.Ordinal).Count());

        // Act 4: one of them reads it, and follows the button.
        await page.SetContentAsync(invitations[0].HtmlBody);
        await page.ScreenshotAsync(new() { Path = Path.Combine(AppContext.BaseDirectory, "playwright-artifacts", $"moodle-invitation-email-{viewportName}.png") });
        await journey.ClickAsync("Choose a password");
        await Expect(page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/ForgotPassword$"));
    }

    private async Task SetUpAsync(MoodleJourney journey)
        => await _site.Host.RunRecipeAsync(journey.Tenant.Name, new JsonObject
        {
            ["name"] = "MoodleInvitations",
            ["steps"] = new JsonArray(new JsonObject
            {
                ["name"] = "Settings",
                ["BaseUrl"] = journey.Tenant.BaseAddress.ToString().TrimEnd('/'),
                ["ResetPasswordSettings"] = new JsonObject { ["AllowResetPassword"] = true },
                ["SmtpSettings"] = new JsonObject
                {
                    ["IsEnabled"] = true,
                    ["DefaultSender"] = "site@example.com",
                    ["DeliveryMethod"] = "SpecifiedPickupDirectory",
                    ["PickupDirectoryLocation"] = "outbox",
                },
            }),
        });

    private List<MimeMessage> ReadOutbox(MoodleJourney journey)
        => [.. new DirectoryInfo(Path.Combine(_site.Host.ContentRootPath, "Sites", journey.Tenant.Name, "Emails", "outbox"))
            .GetFiles()
            .OrderBy(file => file.LastWriteTimeUtc)
            .Select(file => MimeMessage.Load(file.FullName, TestContext.Current.CancellationToken))];
}
