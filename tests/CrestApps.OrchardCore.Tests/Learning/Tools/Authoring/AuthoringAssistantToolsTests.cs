using AuthoringAIToolsStartup = CrestApps.OrchardCore.Learning.AI.AuthoringAIToolsStartup;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.Learning;
using CrestApps.OrchardCore.Learning.AI;
using CrestApps.OrchardCore.Learning.AI.Services;
using CrestApps.OrchardCore.Learning.AI.Tools;
using CrestApps.OrchardCore.Learning.Core.AI;
using CrestApps.OrchardCore.Surveys.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;
using OrchardCore.Html.Models;
using OrchardCore.Infrastructure.Html;
using static CrestApps.OrchardCore.Tests.Learning.Tools.LearningToolTestKit;

namespace CrestApps.OrchardCore.Tests.Learning.Tools.Authoring;

/// <summary>
/// The authoring assistant tools need Use the learning authoring assistant and what the Authoring assistant page checks,
/// make only drafts, say plainly when no AI model is set up, and translate lessons only.
/// </summary>
public sealed class AuthoringAssistantToolsTests
{
    private static readonly string _assistant = LearningAIPermissions.UseAuthoringAssistant.Name;
    private static readonly string _edit = CommonPermissions.EditContent.Name;

    internal static readonly (string Name, Func<AIFunction> Create)[] Tools =
    [
        (DraftCourseOutlineTool.TheName, () => new DraftCourseOutlineTool()),
        (DraftQuizQuestionsTool.TheName, () => new DraftQuizQuestionsTool()),
        (DraftRubricTool.TheName, () => new DraftRubricTool()),
        (TranslateCourseItemTool.TheName, () => new TranslateCourseItemTool()),
    ];

    [Fact]
    public async Task Tools_RefuseSomeoneWhoIsNotSignedIn_OrLacksTheAssistantPermission()
    {
        // Arrange
        var (kit, completer) = await CreateAsync(answer: null);
        await using var _ = kit.Harness;
        var arguments = new Dictionary<string, object> { ["topic"] = "Ladders", ["task"] = "An essay", ["lessonId"] = "item1", ["bankId"] = "bank1", ["language"] = "French" };

        // Act
        var results = new List<object>();

        foreach (var (_, create) in Tools)
        {
            results.Add(await InvokeAsync(kit.Harness, create(), Anonymous, arguments));
            results.Add(await InvokeAsync(kit.Harness, create(), User("eve", _edit), arguments));
        }

        // Assert
        Assert.Equal(4, results.Count(result => Equals(result, LearningToolBase.SignInRequired)));
        Assert.Equal(4, results.Count(result => Equals(result, LearningToolBase.Denied(LearningAIPermissions.UseAuthoringAssistant))));
        completer.Verify(ai => ai.CompleteAsync(It.IsAny<string>(), It.IsAny<IDictionary<string, object>>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never());
    }

    [Fact]
    public async Task TranslateCourseItem_DraftsATranslatedCopyOfALesson_AndRefusesAnyOtherItem()
    {
        // Arrange
        var (kit, _) = await CreateAsync("""{"title":"Sécurité des échelles","body":"<p>Bonjour</p>"}""");
        await using var _ = kit.Harness;
        kit.Items["item1"].Alter<HtmlBodyPart>(part => part.Html = "<p>Hello</p>");
        ContentItem copy = null;
        kit.Content
            .Setup(content => content.CloneAsync(It.IsAny<ContentItem>()))
            .ReturnsAsync((ContentItem source) =>
            {
                copy = new ContentItem { ContentItemId = "copy1", ContentItemVersionId = "copy1-v1", ContentType = source.ContentType, DisplayText = source.DisplayText };
                return copy;
            });
        var author = User("author", _assistant, _edit);

        // Act
        var course = await InvokeAsync(kit.Harness, new TranslateCourseItemTool(), author, new() { ["lessonId"] = "course1", ["language"] = "French" });
        var translated = Parse(await InvokeAsync(kit.Harness, new TranslateCourseItemTool(), author, new() { ["lessonId"] = "item1", ["language"] = "French" }));

        // Assert
        Assert.StartsWith("Nothing was drafted: give a lesson", Assert.IsType<string>(course), StringComparison.Ordinal);
        Assert.StartsWith("A draft translated copy of the lesson was made", translated.GetProperty("message").GetString(), StringComparison.Ordinal);
        Assert.Equal("copy1", translated.GetProperty("drafts")[0].GetProperty("id").GetString());
        Assert.Equal("Sécurité des échelles", copy.DisplayText);
        Assert.Equal("<p>Bonjour</p>", copy.Get<HtmlBodyPart>(nameof(HtmlBodyPart)).Html);
        Assert.False(copy.Published);
    }

    [Fact]
    public async Task DraftCourseOutline_SaysPlainlyWhenNoAIModelIsSetUp_AndMakesNothing()
    {
        // Arrange
        var (kit, completer) = await CreateAsync(answer: null);
        await using var _ = kit.Harness;
        kit.Content.Setup(content => content.NewAsync(It.IsAny<string>())).ReturnsAsync((string type) => new ContentItem { ContentType = type });

        // Act
        var result = await InvokeAsync(kit.Harness, new DraftCourseOutlineTool(), User("author", _assistant, _edit), new() { ["topic"] = "Ladder safety", ["lessonCount"] = 4 });

        // Assert
        Assert.Equal("Nothing was drafted: no AI model is set up for this site. An administrator sets up an AI connection and deployment first.", result);
        completer.Verify(ai => ai.CompleteAsync(LearningAIConstants.Templates.DraftOutline, It.IsAny<IDictionary<string, object>>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once());
        kit.Content.Verify(content => content.CreateAsync(It.IsAny<ContentItem>(), It.IsAny<VersionOptions>()), Times.Never());
    }

    [Fact]
    public void AuthoringStartup_RegistersTheFourDraftToolsOnTheAuthoringFeature()
    {
        // Act
        var tools = GetTools(typeof(AuthoringAIToolsStartup));
        var features = GetFeatures(typeof(AuthoringAIToolsStartup));

        // Assert
        Assert.Equal(Tools.Select(tool => tool.Name).Order(StringComparer.Ordinal), tools.Keys.Order(StringComparer.Ordinal));
        Assert.All(tools.Values, tool =>
        {
            Assert.True(tool.IsSelectable());
            Assert.False(tool.RequiresApproval);
            Assert.Equal("Learning", tool.Category);
        });
        Assert.Equal(LearningAIConstants.Features.Authoring, features.Feature);
        Assert.Contains(AIFeatureIds.Agent, features.Required);
    }

    private static async Task<(AuthoringTestKit Kit, Mock<ILearningAICompleter> Completer)> CreateAsync(string answer)
    {
        var completer = new Mock<ILearningAICompleter>();
        completer
            .Setup(ai => ai.CompleteAsync(It.IsAny<string>(), It.IsAny<IDictionary<string, object>>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(answer);
        var sanitizer = new Mock<IHtmlSanitizerService>();
        sanitizer.Setup(html => html.Sanitize(It.IsAny<string>())).Returns((string html) => html);

        var kit = await AuthoringTestKit.CreateAsync(services =>
        {
            services.AddSingleton(completer.Object);
            services.AddSingleton(sanitizer.Object);
            services.AddScoped<LearningAuthoringAssistant>();
            services.AddSingleton(Mock.Of<IQuestionBankManager>());
        });

        return (kit, completer);
    }
}
