using System.ComponentModel.DataAnnotations;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.Learning;
using CrestApps.OrchardCore.Learning.AITools;
using CrestApps.OrchardCore.Learning.Core.AI;
using CrestApps.OrchardCore.Learning.Core.Surveys;
using CrestApps.OrchardCore.Learning.Models;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Handlers;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.Contents;
using OrchardCore.Html.Models;
using OrchardCore.Infrastructure.Html;
using OrchardCore.Lists.Models;
using static CrestApps.OrchardCore.Tests.Learning.Tools.LearningToolTestKit;

namespace CrestApps.OrchardCore.Tests.Learning.Tools.Authoring;

/// <summary>
/// The course authoring tools act as the course editors do: for someone who may edit the course, with the editors'
/// checks, the enrollment mode and staff changed only by someone who may change them (refused plainly, Fix first #4), and
/// the change published when the course is published and the person may publish.
/// </summary>
public sealed class CourseAuthoringToolsTests
{
    private static readonly string _edit = CommonPermissions.EditContent.Name;
    private static readonly string _publish = CommonPermissions.PublishContent.Name;
    private static readonly string _manageCourses = LearningPermissions.ManageCourses.Name;
    private static readonly string _manageOwn = LearningPermissions.ManageOwnCourses.Name;

    internal static readonly (string Name, Func<AIFunction> Create)[] Tools =
    [
        (FindCoursesTool.TheName, () => new FindCoursesTool()),
        (GetCourseTool.TheName, () => new GetCourseTool()),
        (SaveCourseSettingsTool.TheName, () => new SaveCourseSettingsTool()),
        (SetCourseStaffTool.TheName, () => new SetCourseStaffTool()),
        (SaveCourseOutlineTool.TheName, () => new SaveCourseOutlineTool()),
        (SaveCourseItemSettingsTool.TheName, () => new SaveCourseItemSettingsTool()),
        (CreateCourseTool.TheName, () => new CreateCourseTool()),
        (AddCourseItemsTool.TheName, () => new AddCourseItemsTool()),
    ];

    public static TheoryData<string> ToolNames
    {
        get
        {
            var data = new TheoryData<string>();

            foreach (var (name, _) in Tools)
            {
                data.Add(name);
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(ToolNames))]
    public async Task Tool_RefusesSomeoneWhoIsNotSignedIn_OrMayNotEditTheCourse_AndChangesNothing(string toolName)
    {
        // Arrange
        var kit = await AuthoringTestKit.CreateAsync();
        await using var _ = kit.Harness;
        var tool = Tools.Single(candidate => candidate.Name == toolName).Create();
        var arguments = new Dictionary<string, object>
        {
            ["courseId"] = "course1",
            ["itemId"] = "item1",
            ["passMark"] = 70,
            ["instructors"] = new[] { "ann" },
            ["sections"] = new[] { new { title = "Intro", items = new[] { new { itemId = "item1" } } } },
            ["title"] = "New course",
            ["items"] = new[] { new { type = "PageLesson", title = "New lesson" } },
        };

        // Act
        var anonymous = await InvokeAsync(kit.Harness, tool, Anonymous, arguments);
        var lacking = await InvokeAsync(kit.Harness, tool, User("eve"), arguments);

        // Assert
        Assert.Equal(LearningToolBase.SignInRequired, anonymous);
        Assert.StartsWith("Nothing was", Assert.IsType<string>(lacking), StringComparison.Ordinal);
        Assert.Null(kit.Items["course1"].Get<CoursePart>(nameof(CoursePart)).PassMark);
        Assert.Empty(kit.Items["course1"].Get<CoursePart>(nameof(CoursePart)).Staff);
        Assert.Empty(kit.PublishedIds);
        Assert.Empty(kit.DraftIds);
    }

    [Fact]
    public async Task FindCourses_FindsByTitleOrCode_AndAnInstructorSeesOnlyTheirCourses()
    {
        // Arrange
        var kit = await AuthoringTestKit.CreateAsync();
        await using var _ = kit.Harness;
        await kit.AddCourseAsync("forklift", "Forklift basics", part =>
        {
            part.Code = "FL-101";
            part.Staff = [new CourseStaffMember { UserId = "ann", Role = LearningConstants.CourseStaffRoles.Instructor }];
        });
        await kit.AddCourseAsync("firstaid", "First aid", part => part.Code = "FA-1");

        // Act
        var manager = Parse(await InvokeAsync(kit.Harness, new FindCoursesTool(), User("admin", _manageCourses), new() { ["text"] = "fa-1" }));
        var all = Parse(await InvokeAsync(kit.Harness, new FindCoursesTool(), User("admin", _manageCourses)));
        var instructor = Parse(await InvokeAsync(kit.Harness, new FindCoursesTool(), User("ann", _manageOwn)));

        // Assert
        Assert.Equal("firstaid", Assert.Single(manager.GetProperty("courses").EnumerateArray()).GetProperty("id").GetString());
        Assert.Equal(3, all.GetProperty("total").GetInt32());
        var own = Assert.Single(instructor.GetProperty("courses").EnumerateArray());
        Assert.Equal("forklift", own.GetProperty("id").GetString());
        Assert.Equal("FL-101", own.GetProperty("code").GetString());
    }

    [Fact]
    public async Task GetCourse_ReadsSettingsStaffOutlineItemsAndEnrollmentCounts()
    {
        // Arrange
        var kit = await AuthoringTestKit.CreateAsync();
        await using var _ = kit.Harness;
        kit.Items["course1"].Alter<CoursePart>(part =>
        {
            part.PassMark = 80;
            part.EnrollmentMode = EnrollmentMode.Approval;
            part.StartsUtc = new DateTime(2026, 12, 1, 14, 0, 0, DateTimeKind.Utc);
            part.Staff = [new CourseStaffMember { UserId = "ann", Role = LearningConstants.CourseStaffRoles.Instructor }];
        });
        await kit.AddItemAsync("course1", "item2", sectionId: null);
        await kit.EnrollAsync("bob");

        // Act
        var course = Parse(await InvokeAsync(kit.Harness, new GetCourseTool(), User("admin", _edit), new() { ["courseId"] = "course1" }));

        // Assert
        Assert.Equal("Safety", course.GetProperty("title").GetString());
        Assert.Equal(80, course.GetProperty("passMark").GetDecimal());
        Assert.Equal("Approval", course.GetProperty("enrollmentMode").GetString());
        Assert.Equal("2026-12-01 09:00", course.GetProperty("starts").GetString());
        Assert.False(course.GetProperty("hasEnrollmentKey").GetBoolean());
        Assert.Equal("Ann Lee", Assert.Single(course.GetProperty("staff").EnumerateArray()).GetProperty("person").GetString());
        var section = Assert.Single(course.GetProperty("sections").EnumerateArray());
        Assert.Equal("item1", Assert.Single(section.GetProperty("items").EnumerateArray()).GetProperty("itemId").GetString());
        Assert.Equal("Page lesson", section.GetProperty("items")[0].GetProperty("type").GetString());
        Assert.Equal("item2", Assert.Single(course.GetProperty("unplacedItems").EnumerateArray()).GetProperty("itemId").GetString());
        Assert.Equal(1, course.GetProperty("enrollments").GetProperty("Active").GetInt32());
        Assert.False(course.GetProperty("canChangeEnrollmentSettings").GetBoolean());
    }

    [Fact]
    public async Task SaveCourseSettings_PublishesTheChangeWithTheEditorsChecks_AndTakesDatesInTheUsersTimeZone()
    {
        // Arrange
        var kit = await AuthoringTestKit.CreateAsync();
        await using var _ = kit.Harness;
        var author = User("admin", _edit, _publish, _manageCourses);

        // Act
        var badPassMark = await InvokeAsync(kit.Harness, new SaveCourseSettingsTool(), author, new() { ["courseId"] = "course1", ["passMark"] = 150 });
        var afterRefusal = kit.Items["course1"].Get<CoursePart>(nameof(CoursePart)).PassMark;
        var saved = Parse(await InvokeAsync(kit.Harness, new SaveCourseSettingsTool(), author, new()
        {
            ["courseId"] = "course1",
            ["passMark"] = 70,
            ["starts"] = "2027-01-04T09:00",
            ["enrollmentMode"] = "Open",
            ["requireStaffApproval"] = true,
        }));
        var part = kit.Items["course1"].Get<CoursePart>(nameof(CoursePart));

        // Assert
        Assert.Equal("Nothing was saved: The pass mark is a percentage from 0 to 100.", badPassMark);
        Assert.Null(afterRefusal);
        Assert.Equal("The change is published.", saved.GetProperty("message").GetString());
        Assert.Equal(["course1"], kit.PublishedIds);
        Assert.Equal(70, part.PassMark);
        Assert.Equal(EnrollmentMode.Open, part.EnrollmentMode);
        Assert.Equal(new DateTime(2027, 1, 4, 14, 0, 0, DateTimeKind.Utc), part.StartsUtc);
        Assert.Contains(part.CompletionCriteria, rule => rule.Name == LearningRuleNames.StaffApproval);
    }

    [Fact]
    public async Task SaveCourseSettings_RefusesPlainlyAnEnrollmentModeChangeThePolicyForbids_AndAKeyCourse()
    {
        // Arrange
        var kit = await AuthoringTestKit.CreateAsync();
        await using var _ = kit.Harness;
        var assistant = User("bob", _edit, _publish, _manageOwn);
        kit.Items["course1"].Alter<CoursePart>(part => part.Staff = [new CourseStaffMember { UserId = "bob", Role = LearningConstants.CourseStaffRoles.Assistant }]);

        // Act
        var mode = await InvokeAsync(kit.Harness, new SaveCourseSettingsTool(), assistant, new() { ["courseId"] = "course1", ["enrollmentMode"] = "Open", ["passMark"] = 60 });
        var key = await InvokeAsync(kit.Harness, new SaveCourseSettingsTool(), User("admin", _edit, _manageCourses), new() { ["courseId"] = "course1", ["enrollmentMode"] = "Key" });
        var other = Parse(await InvokeAsync(kit.Harness, new SaveCourseSettingsTool(), assistant, new() { ["courseId"] = "course1", ["passMark"] = 60 }));
        var part = kit.Items["course1"].Get<CoursePart>(nameof(CoursePart));

        // Assert
        Assert.StartsWith("Nothing was saved: the user may not change the enrollment mode", Assert.IsType<string>(mode), StringComparison.Ordinal);
        Assert.StartsWith("Nothing was saved: a course that needs an enrollment key needs a key", Assert.IsType<string>(key), StringComparison.Ordinal);
        Assert.Equal("The change is published.", other.GetProperty("message").GetString());
        Assert.Equal(EnrollmentMode.Closed, part.EnrollmentMode);
        Assert.Equal(60, part.PassMark);
    }

    [Fact]
    public async Task SetCourseStaff_SetsTheRolesGiven_ForAManager_AndRefusesSomeoneWhoMayNot()
    {
        // Arrange
        var kit = await AuthoringTestKit.CreateAsync();
        await using var _ = kit.Harness;

        // Act
        var refused = await InvokeAsync(kit.Harness, new SetCourseStaffTool(), User("carl", _edit, _manageOwn), new() { ["courseId"] = "course1", ["instructors"] = new[] { "carl" } });
        var unknown = await InvokeAsync(kit.Harness, new SetCourseStaffTool(), User("admin", _edit, _publish, _manageCourses), new() { ["courseId"] = "course1", ["graders"] = new[] { "zed" } });
        var set = Parse(await InvokeAsync(kit.Harness, new SetCourseStaffTool(), User("admin", _edit, _publish, _manageCourses), new() { ["courseId"] = "course1", ["instructors"] = new[] { "ann@contoso.com" }, ["graders"] = new[] { "bob" } }));
        var staff = kit.Items["course1"].Get<CoursePart>(nameof(CoursePart)).Staff;

        // Assert
        Assert.StartsWith("Nothing was changed: the user may not change the staff", Assert.IsType<string>(refused), StringComparison.Ordinal);
        Assert.StartsWith("Nothing was changed: no single person", Assert.IsType<string>(unknown), StringComparison.Ordinal);
        Assert.Equal(2, set.GetProperty("staff").GetArrayLength());
        Assert.Contains(staff, member => member.UserId == "ann" && member.Role == LearningConstants.CourseStaffRoles.Instructor);
        Assert.Contains(staff, member => member.UserId == "bob" && member.Role == LearningConstants.CourseStaffRoles.Grader);
        Assert.DoesNotContain(staff, member => member.UserId == "carl");
    }

    [Fact]
    public async Task SaveCourseOutline_PlacesTheCoursesItemsInSections_AndRefusesAnItemOfAnotherCourse()
    {
        // Arrange
        var kit = await AuthoringTestKit.CreateAsync();
        await using var _ = kit.Harness;
        await kit.AddItemAsync("course1", "item2");
        await kit.AddCourseAsync("other", "Other");
        await kit.AddItemAsync("other", "foreign");
        var author = User("admin", _edit, _publish);

        // Act
        var foreign = await InvokeAsync(kit.Harness, new SaveCourseOutlineTool(), author, new()
        {
            ["courseId"] = "course1",
            ["sections"] = new[] { new { title = "Intro", items = new[] { new { itemId = "foreign" } } } },
        });
        var saved = Parse(await InvokeAsync(kit.Harness, new SaveCourseOutlineTool(), author, new()
        {
            ["courseId"] = "course1",
            ["sections"] = new object[]
            {
                new { title = "Start here", opensDaysAfterEnrollment = 0, items = new object[] { new { itemId = "item2" } } },
                new { title = "Then", opensDaysAfterEnrollment = 7, items = new object[] { new { itemId = "item1", required = false } } },
            },
        }));
        var sections = kit.Items["course1"].Get<CourseOutlinePart>(nameof(CourseOutlinePart)).Sections;

        // Assert
        Assert.StartsWith("Nothing was changed: these are not items of the course: foreign", Assert.IsType<string>(foreign), StringComparison.Ordinal);
        Assert.Equal("The change is published.", saved.GetProperty("message").GetString());
        Assert.Equal(["Start here", "Then"], sections.Select(section => section.Title));
        Assert.Equal("item2", Assert.Single(sections[0].Items).ContentItemId);
        Assert.False(Assert.Single(sections[1].Items).Required);
        Assert.Contains(sections[1].ReleaseRules, rule => rule.Name == LearningRuleNames.DaysAfterEnrollment);
    }

    [Fact]
    public async Task SaveCourseItemSettings_ChangesHowAnItemCompletes_AndKeepsTheEditorsChecks()
    {
        // Arrange
        var kit = await AuthoringTestKit.CreateAsync();
        await using var _ = kit.Harness;
        var author = User("admin", _edit, _publish);

        // Act
        var missing = await InvokeAsync(kit.Harness, new SaveCourseItemSettingsTool(), author, new() { ["itemId"] = "course1" });
        var noMinutes = await InvokeAsync(kit.Harness, new SaveCourseItemSettingsTool(), author, new() { ["itemId"] = "item1", ["completionMode"] = CompletionModes.MinimumTime });
        var saved = Parse(await InvokeAsync(kit.Harness, new SaveCourseItemSettingsTool(), author, new()
        {
            ["itemId"] = "item1",
            ["completionMode"] = CompletionModes.MarkedDone,
            ["passMark"] = 75,
            ["opensDaysAfterEnrollment"] = 3,
            ["freePreview"] = true,
        }));
        var part = kit.Items["item1"].Get<CourseItemPart>(nameof(CourseItemPart));

        // Assert
        Assert.StartsWith("Nothing was saved", Assert.IsType<string>(missing), StringComparison.Ordinal);
        Assert.StartsWith("Nothing was saved: Give the minimum time, in minutes.", Assert.IsType<string>(noMinutes), StringComparison.Ordinal);
        Assert.Equal("The change is published.", saved.GetProperty("message").GetString());
        Assert.Equal(CompletionModes.MarkedDone, part.CompletionMode);
        Assert.Equal(75, part.PassMark);
        Assert.True(part.FreePreview);
        Assert.Contains(part.ReleaseRules, rule => rule.Name == LearningRuleNames.DaysAfterEnrollment);
    }

    [Fact]
    public async Task CreateCourse_PublishesByDefault_SavesADraftWhenAsked_OrWhenTheUserMayNotPublish()
    {
        // Arrange
        var kit = await AuthoringTestKit.CreateAsync();
        await using var _ = kit.Harness;
        var author = User("admin", _edit, _publish);

        // Act
        var published = Parse(await InvokeAsync(kit.Harness, new CreateCourseTool(), author, new() { ["title"] = "Food Safety", ["summary"] = "Hygiene and storage." }));
        var draft = Parse(await InvokeAsync(kit.Harness, new CreateCourseTool(), author, new() { ["title"] = "Draft course", ["saveAsDraft"] = true }));
        var noPublishRight = Parse(await InvokeAsync(kit.Harness, new CreateCourseTool(), User("ed", _edit), new() { ["title"] = "Ed's course" }));
        var course = kit.Items[published.GetProperty("courseId").GetString()];

        // Assert
        Assert.Equal("The course is created and published.", published.GetProperty("message").GetString());
        Assert.True(course.Published);
        Assert.Equal(LearningConstants.ContentTypes.Course, course.ContentType);
        Assert.Equal("Food Safety", course.DisplayText);
        Assert.Equal("admin", course.Owner);
        Assert.Equal("Hygiene and storage.", course.Get<CoursePart>(nameof(CoursePart)).Summary);
        Assert.False(draft.GetProperty("published").GetBoolean());
        Assert.False(noPublishRight.GetProperty("published").GetBoolean());
        Assert.Contains(draft.GetProperty("courseId").GetString(), kit.DraftIds);
        Assert.Contains(noPublishRight.GetProperty("courseId").GetString(), kit.DraftIds);
    }

    [Fact]
    public async Task AddCourseItems_CreatesItemsInTheCourse_AndPlacesThemInSectionsByTitle()
    {
        // Arrange
        var kit = await AuthoringTestKit.CreateAsync();
        await using var _ = kit.Harness;
        var author = User("admin", _edit, _publish);

        // Act
        var added = Parse(await InvokeAsync(kit.Harness, new AddCourseItemsTool(), author, new()
        {
            ["courseId"] = "course1",
            ["items"] = new object[]
            {
                new { type = "pagelesson", title = "Hand Washing", body = "Wet your hands.\n\nScrub for 20 seconds.", section = "Hygiene" },
                new { itemId = "item1", section = "Hygiene" },
            },
        }));
        var newId = added.GetProperty("items")[0].GetProperty("itemId").GetString();
        var lesson = kit.Items[newId];
        var sections = kit.Items["course1"].Get<CourseOutlinePart>(nameof(CourseOutlinePart)).Sections;

        // Assert
        Assert.StartsWith("2 item(s) added to the course. Outline: The change is published.", added.GetProperty("message").GetString(), StringComparison.Ordinal);
        Assert.True(lesson.Published);
        Assert.Equal(LearningConstants.ContentTypes.PageLesson, lesson.ContentType);
        Assert.Equal("Hand Washing", lesson.DisplayText);
        Assert.Equal("course1", lesson.Get<ContainedPart>(nameof(ContainedPart)).ListContentItemId);
        Assert.Equal("<p>Wet your hands.</p><p>Scrub for 20 seconds.</p>", lesson.Get<HtmlBodyPart>(nameof(HtmlBodyPart)).Html);
        var hygiene = Assert.Single(sections, section => section.Title == "Hygiene");
        Assert.Equal([newId, "item1"], hygiene.Items.Select(item => item.ContentItemId));
        Assert.DoesNotContain(sections.Where(section => section.Title != "Hygiene"), section => section.Items.Any(item => item.ContentItemId == "item1"));
    }

    [Fact]
    public async Task AddCourseItems_RefusesAnUnknownTypeOrAnItemOfAnotherCourse_AndAddsNothing()
    {
        // Arrange
        var kit = await AuthoringTestKit.CreateAsync();
        await using var _ = kit.Harness;
        await kit.AddCourseAsync("other", "Other");
        await kit.AddItemAsync("other", "foreign");
        var author = User("admin", _edit, _publish);
        var before = kit.Items.Count;

        // Act
        var unknownType = await InvokeAsync(kit.Harness, new AddCourseItemsTool(), author, new()
        {
            ["courseId"] = "course1",
            ["items"] = new object[] { new { type = "PageLesson", title = "Fine" }, new { type = "Podcast", title = "Nope" } },
        });
        var foreign = await InvokeAsync(kit.Harness, new AddCourseItemsTool(), author, new() { ["courseId"] = "course1", ["items"] = new object[] { new { itemId = "foreign" } } });
        var noTitle = await InvokeAsync(kit.Harness, new AddCourseItemsTool(), author, new() { ["courseId"] = "course1", ["items"] = new object[] { new { type = "PageLesson" } } });

        // Assert
        Assert.StartsWith("Nothing was added: 'Podcast' is not a course item type. The course item types are: PageLesson.", Assert.IsType<string>(unknownType), StringComparison.Ordinal);
        Assert.StartsWith("Nothing was added: '", Assert.IsType<string>(foreign), StringComparison.Ordinal);
        Assert.Contains("(foreign) belongs to another course.", (string)foreign, StringComparison.Ordinal);
        Assert.StartsWith("Nothing was added: a new PageLesson needs a title.", Assert.IsType<string>(noTitle), StringComparison.Ordinal);
        Assert.Equal(before, kit.Items.Count);
        Assert.Empty(kit.PublishedIds);
        Assert.Empty(kit.DraftIds);
        Assert.Equal("other", kit.Items["foreign"].Get<ContainedPart>(nameof(ContainedPart)).ListContentItemId);
    }

    [Fact]
    public async Task AddCourseItems_AttachesAnExistingItemNotInACourse_AtTheEndOfTheCourse_AndRefusesAnItemGivenTwice()
    {
        // Arrange
        var kit = await AuthoringTestKit.CreateAsync();
        await using var _ = kit.Harness;
        var author = User("admin", _edit, _publish);
        var loose = new ContentItem { ContentItemId = "loose", ContentType = LearningConstants.ContentTypes.PageLesson, DisplayText = "Knife Skills", Published = true, Latest = true };
        loose.Alter<CourseItemPart>(_ => { });
        await kit.StoreAsync(loose);

        // Act
        var twice = await InvokeAsync(kit.Harness, new AddCourseItemsTool(), author, new()
        {
            ["courseId"] = "course1",
            ["items"] = new object[] { new { itemId = "loose" }, new { itemId = "loose" } },
        });
        var attachedByTheRefusal = kit.Items["loose"].Has<ContainedPart>();
        var added = Parse(await InvokeAsync(kit.Harness, new AddCourseItemsTool(), author, new() { ["courseId"] = "course1", ["items"] = new object[] { new { itemId = "loose" } } }));
        var contained = kit.Items["loose"].Get<ContainedPart>(nameof(ContainedPart));

        // Assert
        Assert.Equal("Nothing was added: 'loose' is given more than once.", twice);
        Assert.False(attachedByTheRefusal);
        Assert.StartsWith("1 item(s) added to the course.", added.GetProperty("message").GetString(), StringComparison.Ordinal);
        var item = Assert.Single(added.GetProperty("items").EnumerateArray());
        Assert.Equal("loose", item.GetProperty("itemId").GetString());
        Assert.Equal("course1", contained.ListContentItemId);
        Assert.Equal(LearningConstants.ContentTypes.Course, contained.ListContentType);
        Assert.Equal(2, contained.Order);
    }

    [Fact]
    public async Task AddCourseItems_SavesANewQuizAsADraft_BecauseItsSurveyStartsWithTheTemplatesSampleQuestions()
    {
        // Arrange
        var kit = await AuthoringTestKit.CreateAsync(services =>
        {
            services.RemoveAll<IContentDefinitionManager>();
            services.AddSingleton(AuthoringTestKit.Definitions(withQuiz: true));
            services.AddScoped(_ => Mock.Of<ILearningSurveyItemResultProvider>(provider => provider.Kind == AuthoringTestKit.QuizKind));
        });
        await using var _ = kit.Harness;
        var author = User("admin", _edit, _publish);

        // Act
        var added = Parse(await InvokeAsync(kit.Harness, new AddCourseItemsTool(), author, new()
        {
            ["courseId"] = "course1",
            ["items"] = new object[]
            {
                new { type = "PageLesson", title = "Storage" },
                new { type = AuthoringTestKit.QuizType, title = "Storage Quiz" },
            },
        }));
        var items = added.GetProperty("items");
        var lesson = kit.Items[items[0].GetProperty("itemId").GetString()];
        var quiz = kit.Items[items[1].GetProperty("itemId").GetString()];

        // Assert
        Assert.NotEqual(lesson.ContentItemId, quiz.ContentItemId);
        Assert.True(lesson.Published);
        Assert.False(items[0].GetProperty("startsWithSampleQuestions").GetBoolean());
        Assert.False(quiz.Published);
        Assert.Contains(quiz.ContentItemId, kit.DraftIds);
        Assert.False(items[1].GetProperty("published").GetBoolean());
        Assert.True(items[1].GetProperty("startsWithSampleQuestions").GetBoolean());
        Assert.Contains("'Storage Quiz' are drafts: their surveys start with the template's sample questions. Write their questions with the survey tools, then publish them.", added.GetProperty("message").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AddCourseItems_ValidatesEveryNewItemBeforeSavingAny_SoAnInvalidOneAddsNothing()
    {
        // Arrange
        var kit = await AuthoringTestKit.CreateAsync();
        await using var _ = kit.Harness;
        var invalid = new ContentValidateResult();
        invalid.Fail(new ValidationResult("The title is too long."));
        kit.Content.Setup(content => content.ValidateAsync(It.Is<ContentItem>(item => item.DisplayText == "Bad"))).ReturnsAsync(invalid);
        var before = kit.Items.Count;

        // Act
        var result = await InvokeAsync(kit.Harness, new AddCourseItemsTool(), User("admin", _edit, _publish), new()
        {
            ["courseId"] = "course1",
            ["items"] = new object[] { new { type = "PageLesson", title = "Good" }, new { type = "PageLesson", title = "Bad" } },
        });

        // Assert
        Assert.Equal("Nothing was added: 'Bad' is not valid: The title is too long.", result);
        Assert.Equal(before, kit.Items.Count);
        Assert.Empty(kit.PublishedIds);
        Assert.Empty(kit.DraftIds);
    }

    [Fact]
    public void CourseItemFactory_SanitizesHtml_AndKeepsTextWithALessThanSignAsPlainParagraphs()
    {
        // Arrange
        var sanitizer = new Mock<IHtmlSanitizerService>();
        sanitizer.Setup(service => service.Sanitize(It.IsAny<string>())).Returns((string html) => "[sanitized]" + html);
        using var services = new ServiceCollection().AddSingleton(sanitizer.Object).BuildServiceProvider();

        // Act
        var comparison = CourseItemFactory.ToHtml(services, "Keep it cold: 3 < 5.\n\nLabel it.");
        var lessOrEqual = CourseItemFactory.ToHtml(services, "x <= y");
        var html = CourseItemFactory.ToHtml(services, "<p>Hi <b>there</b></p>");
        var selfClosing = CourseItemFactory.ToHtml(services, "Line<br/>Next");

        // Assert
        Assert.Equal("<p>Keep it cold: 3 &lt; 5.</p><p>Label it.</p>", comparison);
        Assert.Equal("<p>x &lt;= y</p>", lessOrEqual);
        Assert.Equal("[sanitized]<p>Hi <b>there</b></p>", html);
        Assert.Equal("[sanitized]Line<br/>Next", selfClosing);
    }

    [Fact]
    public void AuthoringStartup_RegistersTheEightToolsOnTheLearningFeature_AndTheAgentCarriesSeventeen()
    {
        // Act
        var tools = GetTools(typeof(AuthoringAIToolsStartup));
        var features = GetFeatures(typeof(AuthoringAIToolsStartup));
        var agent = GetAgents(typeof(AuthoringAgentStartup))[AuthoringAgentStartup.AgentName];

        // Assert
        Assert.Equal(Tools.Select(tool => tool.Name).Order(StringComparer.Ordinal), tools.Keys.Order(StringComparer.Ordinal));
        Assert.All(tools.Values, tool =>
        {
            Assert.Equal("Learning", tool.Category);
            Assert.True(tool.IsSelectable());
            Assert.False(tool.RequiresApproval);
            Assert.False(string.IsNullOrWhiteSpace(tool.Title));
            Assert.False(string.IsNullOrWhiteSpace(tool.Description));
        });
        Assert.Equal(LearningConstants.Features.Learning, features.Feature);
        Assert.Contains(AIFeatureIds.Agent, features.Required);
        Assert.Equal("Learning Authoring Agent", agent.DisplayText);
        Assert.Equal(17, agent.ToolNames.Count);
        Assert.All(Tools, tool => Assert.Contains(tool.Name, agent.ToolNames));
        Assert.Contains("saveCourseworkSettings", agent.ToolNames);
        Assert.Contains("importLearningPackage", agent.ToolNames);
        Assert.Contains(AIFeatureIds.Agent, GetFeatures(typeof(AuthoringAgentStartup)).Required);
    }
}
