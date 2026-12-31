using CrestApps.OrchardCore.Conditions;
using CrestApps.OrchardCore.Surveys;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using CrestApps.OrchardCore.Tests.Surveys.TestSupport;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Surveys.Authoring;

/// <summary>
/// Rules compare the ids of the picked choices, so a rule written with a choice's text or value (by an AI model or by
/// hand in a recipe) is rewritten to the id instead of never holding.
/// </summary>
public sealed class SurveyRuleChoicesTests
{
    [Theory]
    [InlineData(ConditionOperator.Is, "Corner Roasters", ConditionOperator.Is, "c1")]
    [InlineData(ConditionOperator.IsNot, "  corner roasters ", ConditionOperator.IsNot, "c1")]
    [InlineData(ConditionOperator.IsOneOf, "2", ConditionOperator.IsOneOf, "c2")]
    [InlineData(ConditionOperator.Is, "c2", ConditionOperator.Is, "c2")]
    [InlineData(ConditionOperator.Contains, "Daily Grind", ConditionOperator.Is, "c2")]
    [InlineData(ConditionOperator.NotContains, "Daily Grind", ConditionOperator.IsNot, "c2")]
    [InlineData(ConditionOperator.Is, "Somewhere else", ConditionOperator.Is, "Somewhere else")]
    [InlineData(ConditionOperator.Contains, "Grind", ConditionOperator.Contains, "Grind")]
    [InlineData(ConditionOperator.Is, "Twin", ConditionOperator.Is, "Twin")]
    public void UseIds_AValueThatNamesAChoice_BecomesItsId(ConditionOperator given, string value, ConditionOperator expected, string expectedValue)
    {
        // Arrange
        var rule = Rule("q1", given, value);
        var definition = Definition();
        definition.Pages[1].Visibility = new SurveyVisibility { Mode = VisibilityMode.ShowWhen, Rule = rule };

        // Act
        SurveyRuleChoices.UseIds(definition, Registry());

        // Assert
        var condition = Assert.Single(rule.Conditions);
        Assert.Equal(expected, condition.Operator);
        Assert.Equal([expectedValue], condition.Values);
    }

    [Theory]
    [InlineData(ConditionOperator.Contains, "Daily Grind", ConditionOperator.IsOneOf, "c1", "c2")]
    [InlineData(ConditionOperator.NotContains, "Daily Grind", ConditionOperator.IsNoneOf, "c1", "c2")]
    [InlineData(ConditionOperator.Contains, "1", ConditionOperator.Is, "c1")]
    [InlineData(ConditionOperator.Contains, "Grind", ConditionOperator.Contains, "Corner Roasters", "Grind")]
    public void UseIds_ContainsWithSeveralChoices_ReadsEveryOneOfThem(ConditionOperator given, string second, ConditionOperator expected, params string[] expectedValues)
    {
        // Arrange: "is" compares one value, so a respondent who picked only the second choice would be left out.
        var definition = Definition();
        var rule = Rule("q1", given, "Corner Roasters", second);
        definition.Pages[1].Visibility = new SurveyVisibility { Mode = VisibilityMode.ShowWhen, Rule = rule };

        // Act
        SurveyRuleChoices.UseIds(definition, Registry());

        // Assert
        var condition = Assert.Single(rule.Conditions);
        Assert.Equal(expected, condition.Operator);
        Assert.Equal(expectedValues, condition.Values);
    }

    [Theory]
    [InlineData("0", "n0")]
    [InlineData("1", "1")]
    [InlineData("2", "2")]
    [InlineData("3", "n3")]
    [InlineData("4", "4")]
    public void UseIds_ANumberThatIsTheTextOfOneChoiceAndTheValueOfAnother_IsLeftForTheAuthor(string value, string expected)
    {
        // Arrange: "How many children live with you?", whose choices got the export values 1, 2, 3... from the designer.
        // "1" may mean one child or the first choice (none), and only its author knows which.
        var definition = Definition();
        definition.Pages[0].Questions.Add(new SurveyQuestion
        {
            Id = "q3",
            Name = "children",
            ControlType = SurveyControlNames.SingleChoice,
            Choices =
            [
                new SurveyChoice { Id = "n0", Value = "1", Text = "0" },
                new SurveyChoice { Id = "n1", Value = "2", Text = "1" },
                new SurveyChoice { Id = "n2", Value = "4", Text = "2" },
                new SurveyChoice { Id = "n3", Value = "3", Text = "3" },
                new SurveyChoice { Id = "n4", Value = "5", Text = "4" },
            ],
        });
        var rule = Rule("q3", ConditionOperator.Is, value);
        definition.Pages[1].Visibility = new SurveyVisibility { Mode = VisibilityMode.ShowWhen, Rule = rule };

        // Act
        SurveyRuleChoices.UseIds(definition, Registry());

        // Assert
        Assert.Equal([expected], Assert.Single(rule.Conditions).Values);
    }

    [Theory]
    [InlineData(true, false, "c3")]
    [InlineData(false, true, "c4")]
    [InlineData(true, true, "Twin")]
    public void UseIds_AChoiceThatWasRemoved_StandsBackForTheLiveOne(bool firstLive, bool secondLive, string expected)
    {
        // Arrange: a removed choice stays in the list, retired, for the answers that hold it.
        var definition = Definition();
        definition.Pages[0].Questions[0].Choices[2].Retired = !firstLive;
        definition.Pages[0].Questions[0].Choices[3].Retired = !secondLive;
        var rule = Rule("q1", ConditionOperator.Is, "Twin");
        definition.Pages[1].Visibility = new SurveyVisibility { Mode = VisibilityMode.ShowWhen, Rule = rule };

        // Act
        SurveyRuleChoices.UseIds(definition, Registry());

        // Assert
        Assert.Equal([expected], Assert.Single(rule.Conditions).Values);
    }

    [Fact]
    public void UseIds_AValueOnlyARemovedChoiceHas_NamesIt()
    {
        // Arrange
        var definition = Definition();
        definition.Pages[0].Questions[0].Choices[1].Retired = true;
        var rule = Rule("q1", ConditionOperator.Is, "Daily Grind");
        definition.Pages[1].Visibility = new SurveyVisibility { Mode = VisibilityMode.ShowWhen, Rule = rule };

        // Act
        SurveyRuleChoices.UseIds(definition, Registry());

        // Assert
        Assert.Equal(["c2"], Assert.Single(rule.Conditions).Values);
    }

    [Fact]
    public void UseIds_ReachesEveryRuleOfTheSurvey()
    {
        // Arrange
        var definition = Definition();
        var rules = Enumerable.Range(0, 9).Select(_ => Rule("q1", ConditionOperator.Is, "Daily Grind")).ToList();
        var question = definition.Pages[1].Questions[0];
        definition.Pages[1].Visibility = new SurveyVisibility { Mode = VisibilityMode.ShowWhen, Rule = rules[0] };
        question.Visibility = new SurveyVisibility { Mode = VisibilityMode.HideWhen, Rule = rules[1] };
        question.RequiredWhen = rules[2];
        question.EnabledWhen = rules[3];
        definition.Pages[0].Questions[0].Choices[0].Visibility = new SurveyVisibility { Mode = VisibilityMode.ShowWhen, Rule = rules[4] };
        definition.Pages[0].Branches.Add(new SurveyBranch { Rule = rules[5] });
        definition.Endings.Add(new SurveyEnding { Id = "e2", Condition = new SurveyVisibility { Mode = VisibilityMode.ShowWhen, Rule = rules[6] } });
        definition.Quotas.Add(new SurveyQuota { Rule = rules[7] });
        definition.Pages[0].Branches.Add(new SurveyBranch { Rule = new ConditionRule { Groups = [rules[8]] } });

        // Act
        SurveyRuleChoices.UseIds(definition, Registry());

        // Assert
        Assert.All(rules, rule => Assert.Equal(["c2"], rule.Conditions[0].Values));
    }

    [Fact]
    public void UseIds_ACarriedForwardQuestion_NamesTheSourceQuestionsChoices()
    {
        // Arrange
        var definition = Definition();
        definition.Pages[0].Questions.Add(new SurveyQuestion { Id = "q9", Name = "best", ControlType = SurveyControlNames.SingleChoice, ChoicesFrom = "q1" });
        var rule = Rule("q9", ConditionOperator.Is, "Corner Roasters");
        definition.Pages[1].Visibility = new SurveyVisibility { Mode = VisibilityMode.ShowWhen, Rule = rule };

        // Act
        SurveyRuleChoices.UseIds(definition, Registry());

        // Assert
        Assert.Equal(["c1"], rule.Conditions[0].Values);
    }

    [Fact]
    public void UseIds_ATextQuestion_KeepsWhatTheAuthorWrote()
    {
        // Arrange
        var definition = Definition();
        var rule = Rule("q2", ConditionOperator.Contains, "Daily Grind");
        definition.Pages[1].Visibility = new SurveyVisibility { Mode = VisibilityMode.ShowWhen, Rule = rule };

        // Act
        SurveyRuleChoices.UseIds(definition, Registry());

        // Assert
        Assert.Equal(ConditionOperator.Contains, rule.Conditions[0].Operator);
        Assert.Equal(["Daily Grind"], rule.Conditions[0].Values);
    }

    private static ISurveyControlRegistry Registry()
        => ControlsTestServices.Registry(ControlsTestServices.Build().CreateScope().ServiceProvider);

    private static ConditionRule Rule(string source, ConditionOperator comparison, params string[] values)
        => new() { Conditions = [new Condition { Source = source, Operator = comparison, Values = [.. values] }] };

    private static SurveyDefinition Definition()
        => new()
        {
            Pages =
            [
                new SurveyPage
                {
                    Id = "p1",
                    Name = "page_1",
                    Questions =
                    [
                        new SurveyQuestion
                        {
                            Id = "q1",
                            Name = "cafes",
                            ControlType = SurveyControlNames.MultipleChoice,
                            Choices =
                            [
                                new SurveyChoice { Id = "c1", Value = "1", Text = "Corner Roasters" },
                                new SurveyChoice { Id = "c2", Value = "2", Text = "Daily Grind" },
                                new SurveyChoice { Id = "c3", Value = "3", Text = "Twin" },
                                new SurveyChoice { Id = "c4", Value = "4", Text = "Twin" },
                            ],
                        },
                    ],
                },
                new SurveyPage
                {
                    Id = "p2",
                    Name = "page_2",
                    Questions = [new SurveyQuestion { Id = "q2", Name = "why", ControlType = SurveyControlNames.ShortText }],
                },
            ],
        };
}
