using CrestApps.OrchardCore.Conditions;
using CrestApps.OrchardCore.Surveys;
using CrestApps.OrchardCore.Surveys.Core.Controls;
using CrestApps.OrchardCore.Surveys.Core.Controls.Calculated;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Core.Translations;
using CrestApps.OrchardCore.Surveys.Models;

namespace CrestApps.OrchardCore.Tests.Surveys.Authoring;

/// <summary>
/// Choice ids are unique within their question only, so a copy keeps every reference on the question it belongs to.
/// </summary>
public sealed class SurveyDefinitionClonerTests
{
    [Fact]
    public void RegenerateIds_WithTwoQuestionsWhoseChoicesShareIds_KeepsEachKeyOnItsOwnQuestion()
    {
        // Arrange
        var definition = Coffee();

        // Act
        SurveyDefinitionCloner.RegenerateIds(definition);

        // Assert
        var (brand, taste) = (definition.Pages[0].Questions[0], definition.Pages[0].Questions[1]);

        foreach (var question in new[] { brand, taste })
        {
            Assert.Equal([question.Choices[0].Id], question.Scoring.CorrectChoiceIds);
            Assert.Equal([question.Choices[1].Id], question.Scoring.ChoicePoints.Keys);
            Assert.Equal([question.Choices[1].Id], question.Scoring.ChoiceFeedback.Keys);
        }

        Assert.Empty(brand.Choices.Select(choice => choice.Id).Intersect(taste.Choices.Select(choice => choice.Id)));
    }

    [Fact]
    public void RegenerateIds_WithTwoQuestionsWhoseChoicesShareIds_KeepsEachRuleOnTheQuestionItReads()
    {
        // Arrange: a rule on every place that holds one, on the first question.
        var definition = Coffee();
        var next = definition.Pages[1];
        next.Visibility = Show(Is("q1", "c1"));
        next.Questions[0].Visibility = Show(new ConditionRule { Groups = [Is("q1", "c2"), Is("q2", "c2")] });
        next.Questions[0].RequiredWhen = Is("q1", "c1");
        next.Questions[0].EnabledWhen = Is("q1", "c1");
        definition.Pages[0].Branches.Add(new SurveyBranch { Id = "b1", Rule = Is("q1", "c1"), TargetKind = BranchTargetKind.Page, TargetId = "p2" });
        definition.Endings.Add(new SurveyEnding { Id = "e2", Name = "other", Condition = Show(Is("q1", "c1")) });
        definition.Quotas.Add(new SurveyQuota { Id = "k1", Name = "brand", Rule = Is("q1", "c1"), EndingId = "e2" });

        // Act
        SurveyDefinitionCloner.RegenerateIds(definition);

        // Assert
        var (brand, taste) = (definition.Pages[0].Questions[0], definition.Pages[0].Questions[1]);
        var question = definition.Pages[1].Questions[0];
        var branch = definition.Pages[0].Branches[0];

        foreach (var rule in new[] { definition.Pages[1].Visibility.Rule, question.RequiredWhen, question.EnabledWhen, branch.Rule, definition.Endings[1].Condition.Rule, definition.Quotas[0].Rule })
        {
            AssertReads(rule, brand.Id, brand.Choices[0].Id);
        }

        AssertReads(question.Visibility.Rule.Groups[0], brand.Id, brand.Choices[1].Id);
        AssertReads(question.Visibility.Rule.Groups[1], taste.Id, taste.Choices[1].Id);
        Assert.Equal(definition.Pages[1].Id, branch.TargetId);
        Assert.Equal(definition.Endings[1].Id, definition.Quotas[0].EndingId);
    }

    [Fact]
    public void RegenerateIds_KeepsTheTranslationsOfChoicesThatShareIds()
    {
        // Arrange
        var definition = Coffee();
        definition.Translations["fr"] = new()
        {
            [SurveyTextKeys.PageTitle("p1")] = "Café",
            [SurveyTextKeys.Choice("q1", "c1")] = "Le Moulin",
            [SurveyTextKeys.Choice("q2", "c1")] = "Doux",
        };
        definition.TranslationSources["fr"] = new() { [SurveyTextKeys.Choice("q1", "c1")] = "hash" };

        // Act
        SurveyDefinitionCloner.RegenerateIds(definition);

        // Assert
        var (brand, taste) = (definition.Pages[0].Questions[0], definition.Pages[0].Questions[1]);
        var french = definition.Translations["fr"];
        Assert.Equal("Café", french[SurveyTextKeys.PageTitle(definition.Pages[0].Id)]);
        Assert.Equal("Le Moulin", french[SurveyTextKeys.Choice(brand.Id, brand.Choices[0].Id)]);
        Assert.Equal("Doux", french[SurveyTextKeys.Choice(taste.Id, taste.Choices[0].Id)]);
        Assert.Equal("hash", definition.TranslationSources["fr"][SurveyTextKeys.Choice(brand.Id, brand.Choices[0].Id)]);
    }

    [Fact]
    public void RegenerateIds_WithRowsAndChoicesThatShareIds_KeepsThemApart()
    {
        // Arrange: two matching questions, whose rows and choices are both numbered from 1.
        var definition = Coffee();
        definition.Pages[0].Questions = [Matching("q1"), Matching("q2")];
        definition.Pages[1].Visibility = Show(Is("q1.1", "2"));
        definition.Translations["fr"] = new()
        {
            [SurveyTextKeys.Row("q1", "1")] = "Rangée",
            [SurveyTextKeys.Choice("q1", "1")] = "Choix",
        };

        // Act
        SurveyDefinitionCloner.RegenerateIds(definition);

        // Assert
        foreach (var question in definition.Pages[0].Questions)
        {
            Assert.Equal(new Dictionary<string, string> { [question.Rows[0].Id] = question.Choices[1].Id, [question.Rows[1].Id] = question.Choices[0].Id }, question.Scoring.Pairs);
        }

        var first = definition.Pages[0].Questions[0];
        AssertReads(definition.Pages[1].Visibility.Rule, $"{first.Id}.{first.Rows[0].Id}", first.Choices[1].Id);
        Assert.Equal("Rangée", definition.Translations["fr"][SurveyTextKeys.Row(first.Id, first.Rows[0].Id)]);
        Assert.Equal("Choix", definition.Translations["fr"][SurveyTextKeys.Choice(first.Id, first.Choices[0].Id)]);
    }

    [Fact]
    public void RegenerateIds_OfAQuestionThatCarriesChoicesForward_FollowsTheChoicesItOffers()
    {
        // Arrange: the second page's question offers q1's choices, and still has choices of its own with the same ids.
        var definition = Coffee();
        var carrying = Choice("q3", "Which brand would you buy?", "Old one", "Old two");
        carrying.ChoicesFrom = "q1";
        carrying.Scoring = new SurveyQuestionScoring { CorrectChoiceIds = ["c2"] };
        definition.Pages[1].Questions = [carrying];
        definition.Endings[0].Condition = Show(Is("q3", "c1"));

        // Act
        SurveyDefinitionCloner.RegenerateIds(definition);

        // Assert
        var brand = definition.Pages[0].Questions[0];
        Assert.Equal(brand.Id, carrying.ChoicesFrom);
        Assert.Equal([brand.Choices[1].Id], carrying.Scoring.CorrectChoiceIds);
        AssertReads(definition.Endings[0].Condition.Rule, carrying.Id, brand.Choices[0].Id);
    }

    [Fact]
    public void RegenerateIds_OfAQuestionThatCarriesForwardFromACarryingQuestion_FollowsThatQuestionsOwnChoices()
    {
        // Arrange: q3 offers the choices q2 has, also when q2 itself offers those of q1.
        var definition = Coffee();
        definition.Pages[0].Questions[1].ChoicesFrom = "q1";
        var carrying = definition.Pages[1].Questions[0];
        carrying.ChoicesFrom = "q2";

        // Act
        SurveyDefinitionCloner.RegenerateIds(definition);

        // Assert
        Assert.Equal([definition.Pages[0].Questions[1].Choices[0].Id], carrying.Scoring.CorrectChoiceIds);
    }

    [Theory]
    [InlineData("[q1]", "[q1]")]
    [InlineData("if(true, [ Q1 ], '')", "[var:brand]")]
    [InlineData("[brand2]", "[brand]")]
    public void RegenerateIds_OfARuleOnAFormulaThatGivesAChoice_FollowsTheChoicesOfTheQuestionItReads(string variable, string calculated)
    {
        // Arrange: without a value of its own, a choice counts as its id in a formula.
        var definition = Coffee();
        definition.Variables.Add(new SurveyVariable { Name = "brand", Kind = VariableKind.Calculated, Formula = variable });
        definition.Variables.Add(new SurveyVariable { Name = "brand2", Kind = VariableKind.Calculated, Formula = "[q1]" });
        definition.Pages[1].Questions.Add(Calculated("q4", calculated));
        definition.Pages[1].Visibility = Show(Is("var:brand", "c1"));
        definition.Endings[0].Condition = Show(Is("q4", "c2"));

        // Act
        SurveyDefinitionCloner.RegenerateIds(definition);

        // Assert
        var brand = definition.Pages[0].Questions[0];
        AssertReads(definition.Pages[1].Visibility.Rule, "var:brand", brand.Choices[0].Id);
        AssertReads(definition.Endings[0].Condition.Rule, definition.Pages[1].Questions[1].Id, brand.Choices[1].Id);
    }

    [Fact]
    public void RegenerateIds_OfARuleOnAFormulaThatGivesAValue_KeepsTheValue()
    {
        // Arrange: q1's first choice counts as its value in a formula, and the number of cups is no choice at all.
        var definition = Coffee();
        definition.Pages[0].Questions[0].Choices[0].Value = "c1";
        definition.Variables.Add(new SurveyVariable { Name = "brand", Kind = VariableKind.Calculated, Formula = "[q1]" });
        definition.Variables.Add(new SurveyVariable { Name = "cups", Kind = VariableKind.Hidden });
        definition.Pages[1].Visibility = Show(Is("var:brand", "c1"));
        definition.Endings[0].Condition = Show(Is("var:cups", "c2"));

        // Act
        SurveyDefinitionCloner.RegenerateIds(definition);

        // Assert
        AssertReads(definition.Pages[1].Visibility.Rule, "var:brand", "c1");
        AssertReads(definition.Endings[0].Condition.Rule, "var:cups", "c2");
    }

    [Fact]
    public void RegenerateIds_OfAPageWhoseFormulaReadsAQuestionByName_KeepsTheChoicesOfTheOriginal()
    {
        // Arrange: the copied question gets another name, so the copied formula still reads the original one.
        var survey = Coffee();
        survey.Pages[0].Questions.Add(Calculated("q4", "[q1]"));
        survey.Pages[0].Questions[1].Visibility = Show(Is("q4", "c1"));
        var copy = new SurveyDefinition { Pages = [SurveyDefinitionCloner.Clone(survey).Pages[0]] };

        // Act
        SurveyDefinitionCloner.RegenerateIds(copy, survey);

        // Assert
        AssertReads(copy.Pages[0].Questions[1].Visibility.Rule, copy.Pages[0].Questions[2].Id, "c1");
    }

    [Fact]
    public void RegenerateIds_OfAYesNoQuestionWithChoices_KeepsItsAnswers()
    {
        // Arrange: a yes or no question is answered true or false, also when its author wrote these as choices.
        var definition = Coffee();
        var question = definition.Pages[0].Questions[0];
        question.ControlType = SurveyControlNames.Boolean;
        question.Choices = [new SurveyChoice { Id = "true", Text = "Yes" }, new SurveyChoice { Id = "false", Text = "No" }];
        question.Scoring = new SurveyQuestionScoring { CorrectChoiceIds = ["true"] };
        definition.Pages[1].Visibility = Show(Is("q1", "false"));

        // Act
        SurveyDefinitionCloner.RegenerateIds(definition);

        // Assert
        Assert.Equal(["true"], question.Scoring.CorrectChoiceIds);
        AssertReads(definition.Pages[1].Visibility.Rule, question.Id, "false");
    }

    [Fact]
    public void RegenerateIds_OfAQuestionThatCarriesChoicesForward_KeepsTheTranslationsOfItsOwnChoices()
    {
        // Arrange
        var definition = Coffee();
        definition.Pages[1].Questions[0].ChoicesFrom = "q1";
        definition.Translations["fr"] = new() { [SurveyTextKeys.Choice("q3", "c1")] = "Petit" };

        // Act
        SurveyDefinitionCloner.RegenerateIds(definition);

        // Assert
        var carrying = definition.Pages[1].Questions[0];
        Assert.Equal("Petit", definition.Translations["fr"][SurveyTextKeys.Choice(carrying.Id, carrying.Choices[0].Id)]);
    }

    [Fact]
    public void RegenerateIds_WithACategoryNumberedLikeAChoiceOrAnEnding_KeepsThemApart()
    {
        // Arrange
        var definition = Coffee();
        definition.ScoreCategories.Add(new ScoreCategory { Id = "c1", Name = "brands" });
        definition.ScoreCategories.Add(new ScoreCategory { Id = "e1", Name = "taste" });
        definition.Pages[0].Questions[0].Scoring.CategoryId = "c1";
        definition.Pages[0].Questions[1].Scoring.CategoryId = "e1";
        definition.Pages[0].Branches.Add(new SurveyBranch { Id = "b1", TargetKind = BranchTargetKind.Ending, TargetId = "e1" });
        definition.Endings[0].Condition = Show(Is("score:c1", "1"));

        // Act
        SurveyDefinitionCloner.RegenerateIds(definition);

        // Assert
        Assert.Equal(definition.ScoreCategories.Select(category => category.Id), definition.Pages[0].Questions.Select(question => question.Scoring.CategoryId));
        Assert.Equal(definition.Endings[0].Id, definition.Pages[0].Branches[0].TargetId);
        AssertReads(definition.Endings[0].Condition.Rule, "score:" + definition.ScoreCategories[0].Id, "1");
    }

    [Fact]
    public void KeepIds_WithRowsAndChoicesThatShareIds_KeepsThePairs()
    {
        // Arrange: a file numbers both the rows and the choices, and the question kept from an earlier import has its own ids.
        var previous = Matching("q1");
        previous.Rows[0].Id = "row-espresso";
        previous.Rows[1].Id = "row-filter";
        previous.Choices[0].Id = "choice-slow";
        previous.Choices[1].Id = "choice-fast";
        var incoming = Matching("q1");

        // Act
        SurveyDefinitionCloner.KeepIds(incoming, previous);

        // Assert
        Assert.Equal(new Dictionary<string, string> { ["row-espresso"] = "choice-fast", ["row-filter"] = "choice-slow" }, incoming.Scoring.Pairs);
    }

    // Two choice questions on p1 whose choices are both c1 and c2, and a question on p2.
    private static SurveyDefinition Coffee()
        => new()
        {
            Title = "Coffee",
            Pages =
            [
                new SurveyPage { Id = "p1", Name = "page_1", Questions = [Choice("q1", "Which brand?", "Daily Grind", "Roast House"), Choice("q2", "Which taste?", "Mild", "Strong")] },
                new SurveyPage { Id = "p2", Name = "page_2", Questions = [Choice("q3", "Which size?", "Small", "Large")] },
            ],
            Endings = [new SurveyEnding { Id = "e1", Name = "done", IsDefault = true }],
        };

    private static SurveyQuestion Choice(string id, string title, string first, string second)
        => new()
        {
            Id = id,
            Name = id,
            ControlType = "SingleChoice",
            Title = title,
            Choices = [new SurveyChoice { Id = "c1", Text = first }, new SurveyChoice { Id = "c2", Text = second }],
            Scoring = new SurveyQuestionScoring
            {
                CorrectChoiceIds = ["c1"],
                ChoicePoints = new() { ["c2"] = 1 },
                ChoiceFeedback = new() { ["c2"] = "Not quite." },
            },
        };

    private static SurveyQuestion Calculated(string id, string formula)
    {
        var question = new SurveyQuestion { Id = id, Name = id, ControlType = SurveyControlNames.Calculated };
        question.SetSettings(new CalculatedSettings { Formula = formula });

        return question;
    }

    // Espresso (row 1) is fast (choice 2) and filter (row 2) is slow (choice 1).
    private static SurveyQuestion Matching(string id)
        => new()
        {
            Id = id,
            Name = id,
            ControlType = "Matching",
            Rows = [new SurveySubQuestion { Id = "1", Text = "Espresso" }, new SurveySubQuestion { Id = "2", Text = "Filter" }],
            Choices = [new SurveyChoice { Id = "1", Text = "Slow" }, new SurveyChoice { Id = "2", Text = "Fast" }],
            Scoring = new SurveyQuestionScoring { Pairs = new() { ["1"] = "2", ["2"] = "1" } },
        };

    private static SurveyVisibility Show(ConditionRule rule)
        => new() { Mode = VisibilityMode.ShowWhen, Rule = rule };

    private static ConditionRule Is(string source, string value)
        => new() { Conditions = [new Condition { Source = source, Operator = ConditionOperator.Is, Values = [value] }] };

    private static void AssertReads(ConditionRule rule, string source, string value)
    {
        var condition = Assert.Single(rule.Conditions);
        Assert.Equal((source, value), (condition.Source, Assert.Single(condition.Values)));
    }
}
