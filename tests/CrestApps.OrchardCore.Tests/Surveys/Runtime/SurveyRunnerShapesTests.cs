using CrestApps.OrchardCore.Surveys;
using CrestApps.OrchardCore.Surveys.Controls;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using CrestApps.OrchardCore.Surveys.ViewModels;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Surveys.TestSupport;
using Moq;
using OrchardCore.Modules;
using OrchardCore.ResourceManagement;

namespace CrestApps.OrchardCore.Tests.Surveys.Runtime;

/// <summary>
/// The runner's shapes.
/// </summary>
public sealed class SurveyRunnerShapesTests
{
    [Fact]
    public async Task BuildPageAsync_ACheckedAnswer_ShowsWhatTheLastRegisteredReviewPolicyAllows()
    {
        // Arrange: a module replaced the review policy by registering its own after the default, as Orchard Core
        // replacements do; the replacement shows the feedback, the default shows nothing.
        var definition = CheckedDefinition(scored: true);

        // Act
        var feedback = await CheckedFeedbackAsync(definition, new SurveyAnswerFeedback { Correct = true, Feedback = "Well done" }, keyInSettings: false, Policy(ReviewShows.None), Policy(ReviewShows.Feedback));

        // Assert
        Assert.NotNull(feedback);
        Assert.Equal("Well done", feedback.Feedback);
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    public async Task BuildPageAsync_ACheckedAnswer_IsMarkedOnlyWhenItCanBeRightOrWrong(bool scored, bool keyInSettings, bool marked)
    {
        // Arrange: the scorer finds an answer wrong when nothing says which one is right.
        var definition = CheckedDefinition(scored);

        // Act
        var feedback = await CheckedFeedbackAsync(definition, new SurveyAnswerFeedback { Correct = false, Feedback = "Try again", GeneralFeedback = "Thanks" }, keyInSettings, Policy(ReviewShows.Feedback | ReviewShows.GeneralFeedback));

        // Assert
        Assert.Equal(marked ? false : null, feedback.Correct);
        Assert.Equal(marked ? "Try again" : null, feedback.Feedback);
        Assert.Equal("Thanks", feedback.GeneralFeedback);
    }

    private static SurveyDefinition CheckedDefinition(bool scored)
    {
        var question = new SurveyQuestion { Id = "q1", Name = "pick", ControlType = SurveyControlNames.SingleChoice };
        var definition = new SurveyDefinition { Pages = [new SurveyPage { Id = "p1", Questions = [question] }] };
        definition.Scoring.Enabled = scored;
        definition.Scoring.FeedbackMode = FeedbackMode.Immediate;

        return definition;
    }

    private static async Task<SurveyAnswerFeedback> CheckedFeedbackAsync(SurveyDefinition definition, SurveyAnswerFeedback scored, bool keyInSettings, params ISurveyReviewPolicy[] policies)
    {
        var response = new SurveyResponse { ItemId = "r1" };
        response.Answers["q1"] = new SurveyAnswer { CheckedUtc = RuntimeTestHarness.Now };
        var scorer = new Mock<ISurveyControlScorer> { CallBase = true };
        scorer.Setup(item => item.GetFeedback(It.IsAny<SurveyQuestion>(), It.IsAny<SurveyAnswer>())).Returns(scored);
        scorer.Setup(item => item.HasKeyInSettings(It.IsAny<SurveyQuestion>())).Returns(keyInSettings);
        var registry = new Mock<ISurveyControlRegistry>();
        registry.Setup(item => item.GetScorer(SurveyControlNames.SingleChoice)).Returns(scorer.Object);
        var shapes = new SurveyRunnerShapes(
            new ModelShapeFactory(),
            registry.Object,
            logic: null,
            pageViews: null,
            Mock.Of<IResourceManager>(),
            policies,
            Mock.Of<IClock>(clock => clock.UtcNow == RuntimeTestHarness.Now));
        var page = new SurveyPageView { Id = "p1", Questions = [new SurveyQuestionView { Id = "q1", ControlType = SurveyControlNames.SingleChoice }] };
        var shape = (SurveyPageRespondViewModel)await shapes.BuildPageAsync(new Survey(), new SurveyVersion { Definition = definition }, response, page, errors: null, message: null, preview: false, showHidden: false);

        return Assert.IsAssignableFrom<SurveyQuestionRespondViewModel>(Assert.Single(shape.Questions)).Feedback;
    }

    private static ISurveyReviewPolicy Policy(ReviewShows shows)
    {
        var policy = new Mock<ISurveyReviewPolicy>();
        policy.Setup(item => item.GetAllowedFor(It.IsAny<Survey>(), It.IsAny<SurveyDefinition>(), It.IsAny<SurveyResponse>(), It.IsAny<string>(), It.IsAny<DateTime>())).Returns(shows);

        return policy.Object;
    }
}
