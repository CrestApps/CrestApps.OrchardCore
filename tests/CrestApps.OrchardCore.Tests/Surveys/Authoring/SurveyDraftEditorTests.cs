using CrestApps.OrchardCore.Conditions;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Core.Translations;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Tests.Surveys.TestSupport;

namespace CrestApps.OrchardCore.Tests.Surveys.Authoring;

public sealed class SurveyDraftEditorTests
{
    private readonly SurveyDraftEditor _editor = new(AuthoringSurveyHarness.CreateRegistry(), new AuthoringLocalizer<SurveyDraftEditor>());

    [Fact]
    public void Apply_AddQuestion_UsesTheHandlerDefaultsAndAUniqueCode()
    {
        var definition = AuthoringDefinitions.TwoPages();

        var result = _editor.Apply(definition, new SurveyDraftCommand { Command = "addQuestion", PageId = "p1", ControlType = AuthoringSurveyHarness.ChoiceControl, Index = 0 });

        Assert.True(result.Succeeded);
        var added = definition.Pages[0].Questions[0];
        Assert.Equal(result.ItemId, added.Id);
        Assert.Equal(2, added.Choices.Count);
        Assert.Equal("q1", added.Name);
    }

    [Fact]
    public void Apply_AddQuestionFromPreset_UsesTheBaseTypeAndThePreset()
    {
        var definition = AuthoringDefinitions.TwoPages();

        _editor.Apply(definition, new SurveyDraftCommand { Command = "addQuestion", PageId = "p2", Preset = "TestPreset" });

        var added = definition.Pages[1].Questions.Last();
        Assert.Equal(AuthoringSurveyHarness.ChoiceControl, added.ControlType);
        Assert.Equal("preset", added.Placeholder);
    }

    [Fact]
    public void Apply_UnknownType_Fails()
        => Assert.False(_editor.Apply(AuthoringDefinitions.TwoPages(), new SurveyDraftCommand { Command = "addQuestion", ControlType = "Missing" }).Succeeded);

    [Fact]
    public void Apply_MoveQuestionToAnotherPage_MovesIt()
    {
        var definition = AuthoringDefinitions.TwoPages();

        _editor.Apply(definition, new SurveyDraftCommand { Command = "move", QuestionId = "q2", ToPageId = "p2", Index = 0 });

        Assert.Single(definition.Pages[0].Questions);
        Assert.Equal("q2", definition.Pages[1].Questions[0].Id);
    }

    [Fact]
    public void Apply_DuplicateQuestion_InsertsACopyWithNewIds()
    {
        var definition = AuthoringDefinitions.TwoPages();

        var result = _editor.Apply(definition, new SurveyDraftCommand { Command = "duplicate", QuestionId = "q1" });

        var copy = definition.Pages[0].Questions[1];
        Assert.Equal(result.ItemId, copy.Id);
        Assert.NotEqual("q1", copy.Id);
        Assert.DoesNotContain(copy.Choices, choice => choice.Id is "red" or "blue");
        Assert.NotEqual("color", copy.Name);
    }

    [Fact]
    public void Apply_DeleteLastPage_IsRefused()
    {
        var definition = AuthoringDefinitions.TwoPages();
        _editor.Apply(definition, new SurveyDraftCommand { Command = "deletePage", PageId = "p2" });

        var result = _editor.Apply(definition, new SurveyDraftCommand { Command = "deletePage", PageId = "p1" });

        Assert.False(result.Succeeded);
        Assert.Single(definition.Pages);
    }

    [Fact]
    public void Apply_DuplicatePage_CopiesItsQuestionsWithNewCodes()
    {
        var definition = AuthoringDefinitions.TwoPages();

        _editor.Apply(definition, new SurveyDraftCommand { Command = "duplicatePage", PageId = "p1" });

        Assert.Equal(3, definition.Pages.Count);
        var copy = definition.Pages[1];
        Assert.Equal(2, copy.Questions.Count);
        var names = definition.Pages.SelectMany(page => page.Questions).Select(question => question.Name).ToList();
        Assert.Equal(names.Count, names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public void Apply_DuplicateQuestion_CopiesItsTranslations()
    {
        var definition = Translated();

        var result = _editor.Apply(definition, new SurveyDraftCommand { Command = "duplicate", QuestionId = "q1" });

        var copy = definition.Pages[0].Questions[1];
        var french = definition.Translations["fr"];
        Assert.Equal(result.ItemId, copy.Id);
        Assert.Equal("Couleur", french[SurveyTextKeys.QuestionTitle(copy.Id)]);
        Assert.Equal("Rouge", french[SurveyTextKeys.Choice(copy.Id, copy.Choices[0].Id)]);
        Assert.Equal("hash", definition.TranslationSources["fr"][SurveyTextKeys.QuestionTitle(copy.Id)]);
        Assert.Equal("Couleur", french[SurveyTextKeys.QuestionTitle("q1")]);
        Assert.Equal("Rouge", french[SurveyTextKeys.Choice("q1", "red")]);
    }

    [Fact]
    public void Apply_DuplicatePage_CopiesTheTranslationsOfThePageAndItsQuestions()
    {
        var definition = Translated();

        _editor.Apply(definition, new SurveyDraftCommand { Command = "duplicatePage", PageId = "p1" });

        var copy = definition.Pages[1];
        var question = copy.Questions[0];
        var french = definition.Translations["fr"];
        Assert.Equal("Page un", french[SurveyTextKeys.PageTitle(copy.Id)]);
        Assert.Equal("Couleur", french[SurveyTextKeys.QuestionTitle(question.Id)]);
        Assert.Equal("Rouge", french[SurveyTextKeys.Choice(question.Id, question.Choices[0].Id)]);
        Assert.Equal("Page un", french[SurveyTextKeys.PageTitle("p1")]);
        Assert.Equal("Couleur", french[SurveyTextKeys.QuestionTitle("q1")]);
    }

    [Fact]
    public void Apply_DuplicateQuestion_WhoseChoicesShareIdsWithAnother_CopiesOnlyItsOwnReferences()
    {
        // Arrange: q4 numbers its choices as q1 does, and shows when q1 is "red".
        var definition = Translated();
        var other = AuthoringDefinitions.Choice("q4", "shade", "red", "blue");
        other.Scoring = new SurveyQuestionScoring { CorrectChoiceIds = ["blue"] };
        other.Visibility = new SurveyVisibility { Mode = VisibilityMode.ShowWhen, Rule = new ConditionRule { Conditions = [new Condition { Source = "q1", Operator = ConditionOperator.Is, Values = ["red"] }] } };
        definition.Pages[1].Questions.Add(other);

        // Act
        _editor.Apply(definition, new SurveyDraftCommand { Command = "duplicate", QuestionId = "q4" });

        // Assert
        var copy = definition.Pages[1].Questions[2];
        var condition = Assert.Single(copy.Visibility.Rule.Conditions);
        Assert.Equal([copy.Choices[1].Id], copy.Scoring.CorrectChoiceIds);
        Assert.Equal(("q1", "red"), (condition.Source, Assert.Single(condition.Values)));
        Assert.Equal(3, definition.Translations["fr"].Count);
    }

    [Theory]
    [InlineData("duplicate")]
    [InlineData("duplicatePage")]
    public void Apply_DuplicateOfAQuestionThatCarriesChoicesForward_KeepsNamingTheChoicesItOffers(string command)
    {
        // Arrange: q4 offers q1's choices, and still has choices of its own with the same ids.
        var definition = AuthoringDefinitions.TwoPages();
        var carrying = AuthoringDefinitions.Choice("q4", "again", "red", "blue");
        carrying.ChoicesFrom = "q1";
        carrying.Scoring = new SurveyQuestionScoring { CorrectChoiceIds = ["blue"] };
        definition.Pages[1].Questions = [carrying];

        // Act
        _editor.Apply(definition, new SurveyDraftCommand { Command = command, QuestionId = "q4", PageId = "p2" });

        // Assert
        var copy = command == "duplicate" ? definition.Pages[1].Questions[1] : definition.Pages[2].Questions[0];
        Assert.NotEqual("q4", copy.Id);
        Assert.Equal("q1", copy.ChoicesFrom);
        Assert.Equal(["blue"], copy.Scoring.CorrectChoiceIds);
    }

    private static SurveyDefinition Translated()
    {
        var definition = AuthoringDefinitions.TwoPages();
        definition.Translations["fr"] = new Dictionary<string, string>
        {
            [SurveyTextKeys.PageTitle("p1")] = "Page un",
            [SurveyTextKeys.QuestionTitle("q1")] = "Couleur",
            [SurveyTextKeys.Choice("q1", "red")] = "Rouge",
        };
        definition.TranslationSources["fr"] = new Dictionary<string, string> { [SurveyTextKeys.QuestionTitle("q1")] = "hash" };

        return definition;
    }
}
