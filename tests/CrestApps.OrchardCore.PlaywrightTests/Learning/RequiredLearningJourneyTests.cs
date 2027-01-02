using CrestApps.OrchardCore.Learning.Programs;
using CrestApps.OrchardCore.Learning.Programs.Core.Services;
using CrestApps.OrchardCore.Learning.Programs.Models;
using CrestApps.OrchardCore.Learning.Services;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.PlaywrightTests.Learning;

/// <summary>
/// Required learning: a rule that can't run says why on the list, and the people of a rule show why someone could not be
/// enrolled.
/// </summary>
public sealed class RequiredLearningJourneyTests
{
    private readonly SiteFixture _site;

    public RequiredLearningJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task ARuleThatCannotRun_SaysWhy_AndAPersonWhoIsNotEnrolled_ShowsTheReason(string viewportName)
    {
        // Arrange
        await using var admin = await _site.OpenAsync(Viewport.Named(viewportName));

        if (_site.Host is null)
        {
            Assert.Skip("The journey makes its rule on the hosted site.");
        }

        await _site.Host.EnableFeaturesAsync(ShellSettings.DefaultShellName, ProgramsConstants.Features.RequiredLearning);
        var name = $"Forklift safety {viewportName}";
        var id = await CreateRuleAsync(name);

        // Act: the rule's audience was deleted.
        await GotoAsync(admin, $"Admin/learning/required?search={Uri.EscapeDataString(name)}");
        await admin.Page.GetByRole(AriaRole.Button, new() { Name = "Actions" }).First.ClickAsync();
        await admin.Page.GetByText("Run now", new() { Exact = true }).First.ClickAsync();
        await admin.Page.Locator(".modal.show").GetByText("Run now", new() { Exact = true }).Last.ClickAsync();

        // Assert
        var message = admin.Page.Locator(".message-error, .alert-danger").First;
        await Assertions.Expect(message).ToContainTextAsync("The rule did not run. The audience 'warehouse' can't be found.");
        await CheckAsync(admin, "Required learning", "Required-learning-did-not-run");

        // Act and assert: the person is there, with why they have no enrollment.
        await GotoAsync(admin, $"Admin/learning/required/{id}/people");
        var reason = admin.Page.GetByText("Not enrolled: The course's prerequisites are not met.");
        await Assertions.Expect(reason).ToBeVisibleAsync();
        await CheckAsync(admin, "People of a rule", "Required-learning-not-enrolled");
    }

    private Task<string> CreateRuleAsync(string name)
        => _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var rule = new LearningRequirement
            {
                Name = name,
                TargetKind = ProgramsConstants.TargetKinds.Course,
                TargetId = "forklift-safety",
                AudienceName = "warehouse",
                DueRule = RequiredLearningDueRule.DaysAfterRequired,
                DueDays = 30,
                CreatedUtc = DateTime.UtcNow,
            };

            await services.GetRequiredService<LearningRequirementStore>().CreateAsync(rule, TestContext.Current.CancellationToken);
            await services.GetRequiredService<RequiredLearningAssignmentStore>().CreateAsync(
                new RequiredLearningAssignment
                {
                    RequirementId = rule.ItemId,
                    UserId = "ana",
                    RequiredUtc = DateTime.UtcNow,
                    DueUtc = DateTime.UtcNow.AddDays(30),
                    StartError = EnrollmentErrors.PrerequisitesNotMet,
                },
                TestContext.Current.CancellationToken);

            return rule.ItemId;
        });

    private static async Task GotoAsync(SitePage page, string path)
    {
        var response = await page.GotoAsync(path);
        Assert.True(response?.Ok, $"{path} answered {response?.Status}.");
    }

    private static async Task CheckAsync(SitePage page, string name, string screenshot)
    {
        var accessibility = await page.CheckAccessibilityAsync();
        var ux = await page.CheckUxAsync();
        await page.ScreenshotAsync(screenshot);
        PageAssert.NoFindings(name, page, accessibility, ux);
    }
}
