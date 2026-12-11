using CrestApps.Core.AI.Agents;
using CrestApps.OrchardCore.Learning;
using CrestApps.OrchardCore.Learning.AITools;
using CrestApps.OrchardCore.Learning.Core.AI;
using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Services;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.ContentManagement.Records;
using OrchardCore.Contents;
using OrchardCore.Media;
using YesSql;
using YesSql.Sql;
using static CrestApps.OrchardCore.Tests.Learning.Tools.LearningToolTestKit;

namespace CrestApps.OrchardCore.Tests.Learning.Tools;

/// <summary>
/// The learner's own tools act only for the signed-in learner: the catalog (visitors too), self-enrollment without a key,
/// the transcript and marking an item done. Their startups are on the learner page features behind the AI Agent feature.
/// </summary>
public sealed class LearnerSelfServiceToolsTests
{
    private static readonly string _learner = LearningPermissions.AccessLearning.Name;

    [Fact]
    public async Task EnrollMeInCourse_EnrollsInAnOpenCourse_SendsARequestForApproval_AndNeverTakesAKey()
    {
        // Arrange
        var (harness, courses, _) = await LearningAdminToolsTests.CreateAsync(AddLearnerServices);
        await using var _ = harness;
        courses.AddCourse("open", part => part.EnrollmentMode = EnrollmentMode.Open, "Open course");
        courses.AddCourse("approval", part => part.EnrollmentMode = EnrollmentMode.Approval, "Approval course");
        courses.AddCourse("key", part => part.EnrollmentMode = EnrollmentMode.Key, "Key course");
        var ann = User("ann", _learner);

        // Act
        var anonymous = await InvokeAsync(harness, new EnrollMeInCourseTool(), Anonymous, new() { ["courseId"] = "open" });
        var open = Parse(await InvokeAsync(harness, new EnrollMeInCourseTool(), ann, new() { ["courseId"] = "open" }));
        var approval = Parse(await InvokeAsync(harness, new EnrollMeInCourseTool(), ann, new() { ["courseId"] = "approval" }));
        var key = Parse(await InvokeAsync(harness, new EnrollMeInCourseTool(), ann, new() { ["courseId"] = "key", ["enrollmentKey"] = "secret" }));
        var mine = await harness.RunAsync(services => services.GetRequiredService<IEnrollmentStore>().ListByUserAsync("ann"), commit: false);

        // Assert
        Assert.Equal(LearningToolBase.SignInRequired, anonymous);
        Assert.Equal("You are enrolled.", open.GetProperty("message").GetString());
        Assert.Equal("/learning/courses/open/play", open.GetProperty("link").GetString());
        Assert.Equal("Pending", approval.GetProperty("status").GetString());
        Assert.StartsWith("Nothing was done: this course needs an enrollment key", key.GetProperty("message").GetString(), StringComparison.Ordinal);
        Assert.Equal(EnrollmentStatus.Active, mine.Single(enrollment => enrollment.CourseId == "open").Status);
        Assert.Equal(EnrollmentStatus.Pending, mine.Single(enrollment => enrollment.CourseId == "approval").Status);
        Assert.DoesNotContain(mine, enrollment => enrollment.CourseId == "key");
        Assert.All(mine, enrollment => Assert.Equal("ann", enrollment.UserId));
    }

    [Fact]
    public async Task GetMyTranscript_ListsOnlyTheLearnersOwnCompletedCourses()
    {
        // Arrange
        var (harness, _, _) = await LearningAdminToolsTests.CreateAsync(AddLearnerServices);
        await using var _ = harness;
        var annEnrollment = await LearningAdminToolsTests.EnrollAsync(harness, "ann");
        var bobEnrollment = await LearningAdminToolsTests.EnrollAsync(harness, "bob");
        await harness.RunAsync(services => services.GetRequiredService<ILearnerProgressService>().CompleteItemAsync(annEnrollment, "item1", "admin", "Done"));
        await harness.RunAsync(services => services.GetRequiredService<ILearnerProgressService>().CompleteItemAsync(bobEnrollment, "item1", "admin", "Done"));

        // Act
        var ann = Parse(await InvokeAsync(harness, new GetMyTranscriptTool(), User("ann", _learner)));
        var carl = await InvokeAsync(harness, new GetMyTranscriptTool(), User("carl", _learner));
        var lacking = await InvokeAsync(harness, new GetMyTranscriptTool(), User("ann"));

        // Assert
        var course = Assert.Single(ann.GetProperty("courses").EnumerateArray());
        Assert.Equal("Safety", course.GetProperty("course").GetString());
        Assert.Equal("2026-11-02 07:00", course.GetProperty("completed").GetString());
        Assert.Equal("The learner has not completed any course yet.", carl);
        Assert.Equal(LearningToolBase.Denied(LearningPermissions.AccessLearning), lacking);
    }

    [Fact]
    public async Task MarkMyCourseItemDone_MarksAnItemDoneInTheLearnersOwnEnrollment_Only()
    {
        // Arrange
        var (harness, courses, _) = await LearningAdminToolsTests.CreateAsync(AddLearnerServices);
        await using var _ = harness;
        courses.AddItem("course1", "done1", completionMode: CompletionModes.MarkedDone);
        var enrollment = await LearningAdminToolsTests.EnrollAsync(harness, "ann");

        // Act
        var bob = await InvokeAsync(harness, new MarkMyCourseItemDoneTool(), User("bob", _learner), new() { ["courseId"] = "course1", ["itemId"] = "done1" });
        var viewed = await InvokeAsync(harness, new MarkMyCourseItemDoneTool(), User("ann", _learner), new() { ["courseId"] = "course1", ["itemId"] = "item1" });
        var done = Parse(await InvokeAsync(harness, new MarkMyCourseItemDoneTool(), User("ann", _learner), new() { ["courseId"] = "course1", ["itemId"] = "done1" }));
        var progress = await harness.RunAsync(services => services.GetRequiredService<ILearnerProgressService>().GetAsync(enrollment.ItemId), commit: false);

        // Assert
        Assert.StartsWith("Nothing was marked", Assert.IsType<string>(bob), StringComparison.Ordinal);
        Assert.StartsWith("Nothing was marked", Assert.IsType<string>(viewed), StringComparison.Ordinal);
        Assert.StartsWith("The item is done", done.GetProperty("message").GetString(), StringComparison.Ordinal);
        Assert.Equal(CourseItemState.Completed, progress.Find("done1").State);
        Assert.NotEqual(CourseItemState.Completed, progress.Find("item1")?.State ?? CourseItemState.NotStarted);
    }

    [Fact]
    public async Task SearchCourseCatalog_FindsPublishedCoursesForAVisitor_WithWhetherThePersonCanEnroll()
    {
        // Arrange
        var (harness, courses, _) = await LearningAdminToolsTests.CreateAsync(
            services =>
            {
                AddLearnerServices(services);
                AddCatalogServices(services);
            },
            CreateContentItemIndexAsync,
            [new ContentItemIndexProvider()]);
        await using var _ = harness;
        var open = courses.AddCourse("open", part => part.EnrollmentMode = EnrollmentMode.Open, "Forklift basics");
        var key = courses.AddCourse("key", part => part.EnrollmentMode = EnrollmentMode.Key, "Forklift advanced");
        var other = courses.AddCourse("other", part => part.EnrollmentMode = EnrollmentMode.Open, "First aid");
        await harness.RunAsync(async services =>
        {
            var session = services.GetRequiredService<ISession>();
            await session.SaveAsync(open);
            await session.SaveAsync(key);
            await session.SaveAsync(other);
        });
        await LearningAdminToolsTests.EnrollAsync(harness, "ann", courseId: "open");
        var visitor = Anonymous;
        var ann = User("ann", _learner, CommonPermissions.ViewContent.Name);

        // Act
        var forVisitor = await InvokeAsync(harness, new SearchCourseCatalogTool(), visitor, new() { ["text"] = "Forklift" });
        var asVisitor = await InvokeAsync(harness, new SearchCourseCatalogTool(), User("guest", CommonPermissions.ViewContent.Name), new() { ["text"] = "Forklift" });
        var forAnn = Parse(await InvokeAsync(harness, new SearchCourseCatalogTool(), ann, new() { ["text"] = "Forklift" }));

        // Assert
        Assert.Equal(LearningToolBase.Denied(CommonPermissions.ViewContent), forVisitor);
        var guestRows = Parse(asVisitor).GetProperty("courses").EnumerateArray().ToArray();
        Assert.Equal(2, guestRows.Length);
        var annRows = forAnn.GetProperty("courses").EnumerateArray().ToDictionary(row => row.GetProperty("id").GetString(), row => row.GetProperty("enrollment").GetString());
        Assert.Equal("Enrolled already.", annRows["open"]);
        Assert.Equal("Needs an enrollment key, typed on the course page.", annRows["key"]);
        Assert.DoesNotContain("other", annRows.Keys);
        Assert.Equal("/courses/key", guestRows.Single(row => row.GetProperty("id").GetString() == "key").GetProperty("link").GetString());
    }

    [Fact]
    public void Startups_RegisterTheLearnerToolsOnTheLearnerFeatures_AndTheAgentsCarryThem()
    {
        // Act
        var learnerTools = GetTools(typeof(LearnerAIToolsStartup));
        var selfEnrollment = GetTools(typeof(SelfEnrollmentAIToolsStartup));
        var records = GetAgents(typeof(LearnerRecordsAgentStartup))[LearnerRecordsAgentStartup.AgentName];

        // Assert
        Assert.Equal([GetMyTranscriptTool.TheName, MarkMyCourseItemDoneTool.TheName, SearchCourseCatalogTool.TheName], learnerTools.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(EnrollMeInCourseTool.TheName, Assert.Single(selfEnrollment.Keys));
        Assert.All(learnerTools.Values.Concat(selfEnrollment.Values), tool => Assert.False(tool.RequiresApproval));
        Assert.Equal(LearningConstants.Features.LearnerPages, GetFeatures(typeof(LearnerAIToolsStartup)).Feature);
        Assert.Equal(LearningConstants.Features.SelfEnrollment, GetFeatures(typeof(SelfEnrollmentAIToolsStartup)).Feature);
        Assert.Equal(7, records.ToolNames.Count);
        Assert.Contains(GetMyTranscriptTool.TheName, records.ToolNames);
        Assert.Contains(AIFeatureIds.Agent, GetFeatures(typeof(LearnerRecordsAgentStartup)).Required);
    }

    private static void AddLearnerServices(IServiceCollection services)
    {
        services.AddScoped<LearnerOwnRecords>();
        services.AddSingleton<SelfEnrollmentMarker>();
    }

    private static void AddCatalogServices(IServiceCollection services)
    {
        var definitions = new Mock<IContentDefinitionManager>();
        definitions.Setup(manager => manager.ListTypeDefinitionsAsync()).ReturnsAsync([new ContentTypeDefinition(LearningConstants.ContentTypes.Course, "Course", [new ContentTypePartDefinition(nameof(CoursePart), new ContentPartDefinition(nameof(CoursePart)), [])], [])]);

        var contentManager = new Mock<IContentManager>();
        contentManager
            .Setup(manager => manager.PopulateAspectAsync(It.IsAny<ContentItem>(), It.IsAny<ContentItemMetadata>()))
            .Returns<ContentItem, ContentItemMetadata>((item, metadata) =>
            {
                metadata.DisplayRouteValues = new RouteValueDictionary { ["area"] = "Courses", ["id"] = item.ContentItemId };

                return Task.FromResult(metadata);
            });

        var links = new Mock<LinkGenerator>();
        links
            .Setup(generator => generator.GetPathByAddress(It.IsAny<RouteValuesAddress>(), It.IsAny<RouteValueDictionary>(), It.IsAny<Microsoft.AspNetCore.Http.PathString>(), It.IsAny<Microsoft.AspNetCore.Http.FragmentString>(), It.IsAny<LinkOptions>()))
            .Returns<RouteValuesAddress, RouteValueDictionary, Microsoft.AspNetCore.Http.PathString, Microsoft.AspNetCore.Http.FragmentString, LinkOptions>((address, _, pathBase, _, _) => $"{pathBase}/courses/{address.ExplicitValues["id"]}");

        services.RemoveAll<IContentDefinitionManager>();
        services.AddSingleton(definitions.Object);
        services.RemoveAll<IContentManager>();
        services.AddSingleton(contentManager.Object);
        services.AddSingleton(links.Object);
        services.AddSingleton(Mock.Of<IMediaFileStore>());
        services.AddScoped<CourseCategoryService>();
        services.AddScoped<CourseCatalogService>();
    }

    private static async Task CreateContentItemIndexAsync(ISchemaBuilder schema)
        => await schema.CreateMapIndexTableAsync<ContentItemIndex>(table => table
            .Column<string>("ContentItemId", column => column.WithLength(26))
            .Column<string>("ContentItemVersionId", column => column.WithLength(26))
            .Column<bool>("Latest")
            .Column<bool>("Published")
            .Column<string>("ContentType", column => column.WithLength(255))
            .Column<DateTime>("ModifiedUtc", column => column.Nullable())
            .Column<DateTime>("PublishedUtc", column => column.Nullable())
            .Column<DateTime>("CreatedUtc", column => column.Nullable())
            .Column<string>("Owner", column => column.Nullable().WithLength(255))
            .Column<string>("Author", column => column.Nullable().WithLength(255))
            .Column<string>("DisplayText", column => column.Nullable().WithLength(255)));
}
