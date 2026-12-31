using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Surveys;
using CrestApps.OrchardCore.Surveys.Core.Scoring;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Tests.Surveys.TestSupport;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Surveys.Scoring;

/// <summary>
/// Which answers can be right or wrong: a plain survey's answers are neither, so they are never marked "Incorrect".
/// </summary>
public sealed class SurveyScoringKeysTests
{
    [Theory]
    [InlineData(false, false, null, false)]
    [InlineData(false, true, null, true)]
    [InlineData(true, false, null, true)]
    [InlineData(true, false, 0, false)]
    [InlineData(true, true, 0, true)]
    public void MarksAnswers_OnlyAKeyOrPointsMakeAnAnswerRightOrWrong(bool scored, bool key, int? points, bool expected)
    {
        // Arrange
        var definition = new SurveyDefinition();
        definition.Scoring.Enabled = scored;
        var question = new SurveyQuestion { Id = "q1", Scoring = new SurveyQuestionScoring { Points = points, CorrectChoiceIds = key ? ["a"] : [] } };

        // Act & Assert
        Assert.Equal(expected, SurveyScoringKeys.MarksAnswers(definition, question, scorer: null));
    }

    [Theory]
    [InlineData(SurveyControlNames.FillInBlanks, "Coffee comes from a [[bean|seed]].", true)]
    [InlineData(SurveyControlNames.ChoiceBlanks, "Coffee comes from a [[bean]].", true)]
    [InlineData(SurveyControlNames.FillInBlanks, "Coffee comes from a bean.", false)]
    [InlineData(SurveyControlNames.ShortText, "Coffee comes from a [[bean]].", false)]
    public void MarksAnswers_OfAQuestionWithBlanks_ReadsTheKeyInItsText(string controlType, string text, bool expected)
    {
        // Arrange: the answers of blanks are written in the text of the question, not in its scoring.
        using var services = ControlsTestServices.Build();
        using var scope = services.CreateScope();
        var scorer = ControlsTestServices.Registry(scope.ServiceProvider).GetScorer(controlType);
        var question = new SurveyQuestion { Id = "q1", ControlType = controlType, Settings = new JsonObject { ["Text"] = text } };

        // Act & Assert
        Assert.Equal(expected, SurveyScoringKeys.MarksAnswers(new SurveyDefinition(), question, scorer));
    }
}
