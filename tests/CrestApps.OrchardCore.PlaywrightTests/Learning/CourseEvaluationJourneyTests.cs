using System.Text.RegularExpressions;
using CrestApps.OrchardCore.FollowUps.Core.Services;
using CrestApps.OrchardCore.FollowUps.Models;
using CrestApps.OrchardCore.Learning;
using CrestApps.OrchardCore.Learning.Business;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Services;
using CrestApps.OrchardCore.Learning.Surveys;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Staff;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Surveys;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.ContentManagement;
using OrchardCore.Entities;
using OrchardCore.Html.Models;
using OrchardCore.Lists.Models;
using OrchardCore.Settings;
using OrchardCore.Title.Models;
using static Microsoft.Playwright.Assertions;

namespace CrestApps.OrchardCore.PlaywrightTests.Learning;

/// <summary>
/// Evaluating a course: a training manager makes the rule that asks a learner's manager about a completed course and
/// shares the answer; the manager answers from their notification; the learner reads it on the completed course. Then a
/// needs assessment suggests a course.
/// </summary>
public sealed class CourseEvaluationJourneyTests
{
    private const string Learner = "lena";

    private const string Manager = "marco";

    private const string CourseTitle = "Forklift basics";

    private readonly SiteFixture _site;

    public CourseEvaluationJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task ACompletedCourse_IsEvaluated_AndTheLearnerReadsWhatTheirManagerAnswered(string viewportName)
    {
        if (_site.SkipReason is not null || _site.Host is null)
        {
            Assert.Skip(_site.SkipReason ?? "The journey sets up a site of its own in the hosted site.");
        }

        // Arrange
        var viewport = Viewport.Named(viewportName);
        var tenant = await _site.Host.CreateTenantAsync(LearningBusinessConstants.Recipes.TrainingBusiness, StaffConstants.Features.Staff);
        var courseId = await _site.Host.InTenantAsync(tenant.Name, CreateCourseAsync);
        await _site.Host.InTenantAsync(tenant.Name, services => CreateSurveyAsync(services, "How did the course work out?", LearningSurveysConstants.ManagerFollowUpTemplate));
        var (needsId, needsToken) = await _site.Host.InTenantAsync(tenant.Name, services => CreateSurveyAsync(services, "What do you need to learn?", LearningSurveysConstants.NeedsAssessmentTemplate));
        var learnerId = await _site.Host.InTenantAsync(tenant.Name, CreatePeopleAsync);

        // Act 1: the training manager makes the rule.
        await using var owner = await _site.OpenAsync(tenant.BaseAddress, viewport);
        await owner.SignInAsync(TestSiteLogin.UserName, TestSiteLogin.Password);
        await owner.GotoAsync("Admin/learning/evaluations");
        await CheckAsync(owner, "evaluation-rules-empty");
        await owner.Page.GetByRole(AriaRole.Button, new() { Name = "Add evaluation rule" }).ClickAsync();
        await owner.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await owner.Page.GetByLabel("Name", new() { Exact = true }).FillAsync("Ask the manager");
        await owner.Page.GetByLabel("Survey", new() { Exact = true }).SelectOptionAsync(new SelectOptionValue { Label = "How did the course work out?" });
        await owner.Page.GetByLabel("Who answers").SelectOptionAsync(new SelectOptionValue { Label = "The learner's manager" });
        await owner.Page.GetByLabel("Days after the completion").FillAsync("0");
        await owner.Page.GetByLabel("The learner can read what their manager answered").CheckAsync();
        await CheckAsync(owner, "evaluation-rule-editor");
        await owner.Page.GetByRole(AriaRole.Button, new() { Name = "Save", Exact = true }).ClickAsync();
        await owner.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await Expect(new AdminListPage(owner).Row("ask the manager")).ToContainTextAsync("On completion");
        await CheckAsync(owner, "evaluation-rules");

        // ... and maps what people need to a course.
        await owner.GotoAsync($"Admin/surveys/{needsId}/access");
        var digital = owner.Page.Locator("[data-course-suggestion='digital']");
        await digital.Locator("button[data-bs-toggle='dropdown']").ClickAsync();
        await owner.Page.Locator(".bs-searchbox input:visible").FillAsync("Forklift");
        await owner.Page.Locator(".dropdown-menu.show").GetByText(CourseTitle).First.ClickAsync();
        await owner.Page.Keyboard.PressAsync("Escape");
        await Expect(digital).ToContainTextAsync(CourseTitle);
        await CheckAsync(owner, "survey-course-suggestions");
        await owner.Page.GetByRole(AriaRole.Button, new() { Name = "Save", Exact = true }).First.ClickAsync();
        await owner.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        // Act 2: the learner completes the course, and the manager is asked.
        var enrollmentId = await _site.Host.InTenantAsync(tenant.Name, services => CompleteAsync(services, learnerId, courseId));
        await _site.Host.InTenantAsync(tenant.Name, services => services.GetRequiredService<FollowUpProcessor>().RunDueAsync());
        await owner.GotoAsync($"Admin/learning/enrollments/{enrollmentId}");
        await Expect(owner.Page.Locator("main, .ta-content").First).ToContainTextAsync("Training evaluation");
        await CheckAsync(owner, "enrollment-follow-ups");

        await using var manager = await _site.OpenAsync(tenant.BaseAddress, viewport);
        await manager.SignInAsync(Manager, TestSiteLogin.Password);
        await manager.GotoAsync("notifications");
        await manager.Page.Locator(".user-notifications a").First.ClickAsync();

        // The link opens the questions at once.
        await manager.Page.WaitForURLAsync("**/s/r/**");
        await Expect(manager.Page.Locator("main")).ToContainTextAsync($"{CourseTitle}. {Learner} can read your answers.");

        // Each question is found by what a screen reader says it is.
        var used = manager.Page.GetByRole(AriaRole.Group, new() { Name = $"How often do you see {Learner} use what the course taught?" })
            .Or(manager.Page.GetByRole(AriaRole.Radiogroup, new() { Name = $"How often do you see {Learner} use what the course taught?" })).First;
        await used.GetByRole(AriaRole.Radio, new() { Name = "Every week" }).CheckAsync(new() { Force = true });
        await manager.Page.GetByRole(AriaRole.Textbox, new() { Name = "What would help them to use it more?" }).FillAsync("More time in the yard.");
        await CheckAsync(manager, "evaluation-survey");
        await manager.Page.Locator("button[name='direction'][value='finish']").ClickAsync();
        await manager.Page.WaitForURLAsync("**/done");
        await CheckAsync(manager, "evaluation-done");

        // Act 3: the learner reads the answer on the completed course.
        await using var learner = await _site.OpenAsync(tenant.BaseAddress, viewport);
        await learner.SignInAsync(Learner, TestSiteLogin.Password);
        await learner.GotoAsync($"learning/courses/{courseId}/completed");
        await CheckAsync(learner, "completed-with-manager-answer");
        await learner.Page.GetByRole(AriaRole.Link, new() { Name = "What your manager answered" }).First.ClickAsync();
        await learner.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await Expect(learner.Page.Locator("main")).ToContainTextAsync("More time in the yard.");
        await Expect(learner.Page.Locator("main")).ToContainTextAsync($"What your manager answered about {CourseTitle}.");
        await Expect(learner.Page.GetByRole(AriaRole.Link, new() { Name = "Back to the course" })).ToHaveAttributeAsync("href", new Regex("/learning/courses/[^/]+/completed$"));
        await CheckAsync(learner, "manager-answers");

        // Act 4: the needs assessment suggests the course.
        await learner.GotoAsync($"s/{needsToken}");
        await learner.Page.Locator("main form button[type='submit']").First.ClickAsync();
        await learner.Page.WaitForURLAsync("**/s/r/**");

        while (!learner.Page.Url.EndsWith("/done", StringComparison.Ordinal))
        {
            var need = learner.Page.GetByRole(AriaRole.Radio, new() { Name = "Very much" });

            if (await need.CountAsync() > 0)
            {
                await need.First.CheckAsync(new() { Force = true });
            }

            // The next page is another document, so the mark is gone once it is there.
            await learner.Page.EvaluateAsync("() => { document.documentElement.dataset.answered = 'true'; }");
            await learner.Page.Locator("button[name='direction'][value='finish'], button[name='direction'][value='next']").First.ClickAsync();
            await learner.Page.WaitForFunctionAsync("() => document.readyState === 'complete' && !document.documentElement.dataset.answered");
        }

        await Expect(learner.Page.Locator("[data-suggested-courses]")).ToContainTextAsync(CourseTitle);
        await CheckAsync(learner, "suggested-courses");
    }

    private static async Task CheckAsync(SitePage page, string name)
    {
        var accessibility = await page.CheckAccessibilityAsync();
        var ux = await page.CheckUxAsync();
        await page.ScreenshotAsync(name);

        PageAssert.NoFindings(name, page, accessibility, ux);
    }

    private static async Task<string> CreateCourseAsync(IServiceProvider services)
    {
        // The journey runs at any hour, so the site sends follow-ups at any hour.
        var siteService = services.GetRequiredService<ISiteService>();
        var site = await siteService.LoadSiteSettingsAsync();
        site.Put(new FollowUpSettings { Kinds = { [LearningSurveysConstants.EvaluationFollowUpKind] = new FollowUpKindSettings() } });
        await siteService.UpdateSiteSettingsAsync(site);

        var contentManager = services.GetRequiredService<IContentManager>();
        var course = await contentManager.NewAsync(LearningConstants.ContentTypes.Course);
        course.DisplayText = CourseTitle;
        course.Alter<TitlePart>(part => part.Title = CourseTitle);
        await contentManager.CreateAsync(course, VersionOptions.Draft);

        var lesson = await contentManager.NewAsync(LearningConstants.ContentTypes.PageLesson);
        lesson.DisplayText = "Before you drive";
        lesson.Alter<TitlePart>(part => part.Title = "Before you drive");
        lesson.Alter<HtmlBodyPart>(part => part.Html = "<p>Walk around the truck first.</p>");
        lesson.Alter<ContainedPart>(part =>
        {
            part.ListContentItemId = course.ContentItemId;
            part.ListContentType = course.ContentType;
        });
        await contentManager.CreateAsync(lesson, VersionOptions.Published);
        course.Alter<CourseOutlinePart>(part => part.Sections = [new CourseSection { Id = "s1", Title = "Basics", Items = [new CourseOutlineItem { ContentItemId = lesson.ContentItemId }] }]);
        await contentManager.UpdateAsync(course);
        await contentManager.PublishAsync(course);

        return course.ContentItemId;
    }

    private static async Task<(string Id, string Token)> CreateSurveyAsync(IServiceProvider services, string title, string template)
    {
        var survey = await services.GetRequiredService<ISurveyManager>().CreateSurveyAsync(new SurveyCreateRequest { Title = title, Template = template });
        var published = await services.GetRequiredService<ISurveyPublisher>().PublishAsync(survey.ItemId, "First", "admin");

        Assert.True(published.Succeeded, string.Join(", ", published.Messages.Select(message => message.Message)));

        var collectors = await services.GetRequiredService<SurveyCollectorStore>().ListBySurveyAsync(survey.ItemId);

        return (survey.ItemId, collectors.First(collector => collector.Kind == SurveyCollectorKinds.WebLink).Token);
    }

    private static async Task<string> CreatePeopleAsync(IServiceProvider services)
    {
        var learnerId = await OrchardTestHost.CreateUserAsync(services, Learner);
        var managerId = await OrchardTestHost.CreateUserAsync(services, Manager);
        var staff = services.GetRequiredService<IStaffMemberManager>();
        var manager = await staff.NewAsync();
        manager.DisplayName = "Marco Diaz";
        manager.UserId = managerId;
        await staff.CreateAsync(manager);
        var learner = await staff.NewAsync();
        learner.DisplayName = "Lena Park";
        learner.UserId = learnerId;
        learner.ManagerId = manager.ItemId;
        await staff.CreateAsync(learner);

        return learnerId;
    }

    private static async Task<string> CompleteAsync(IServiceProvider services, string learnerId, string courseId)
    {
        var enrollments = services.GetRequiredService<IEnrollmentService>();
        var enrolled = await enrollments.EnrollAsync(new EnrollmentRequest
        {
            UserId = learnerId,
            CourseId = courseId,
            Source = LearningConstants.EnrollmentSources.Manual,
            SourceId = "journey",
        });

        Assert.True(enrolled.Succeeded, enrolled.ErrorCode);

        var completed = await enrollments.ChangeStatusAsync(enrolled.Enrollment.ItemId, EnrollmentStatus.Completed, "admin", "Passed in class.");

        Assert.True(completed.Succeeded, completed.ErrorCode);

        return enrolled.Enrollment.ItemId;
    }
}
