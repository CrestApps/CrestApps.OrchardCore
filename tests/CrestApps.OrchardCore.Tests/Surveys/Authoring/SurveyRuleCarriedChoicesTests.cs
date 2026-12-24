using CrestApps.OrchardCore.Conditions;
using CrestApps.OrchardCore.Surveys;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using CrestApps.OrchardCore.Tests.Surveys.TestSupport;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Surveys.Authoring;

/// <summary>
/// A question with carried-forward choices has none of its own: the logic editor offers, and a rule's description
/// names, the choices of the question it carries them from.
/// </summary>
public sealed class SurveyRuleCarriedChoicesTests
{
    [Fact]
    public void RuleSources_ACarriedForwardQuestion_OffersTheSourceQuestionsChoices()
    {
        // Arrange
        var registry = ControlsTestServices.Registry(ControlsTestServices.Build().CreateScope().ServiceProvider);

        // Act
        var json = SurveyRuleSources.Build(Definition(), registry, lastPageIndex: 0);

        // Assert: the carried question's entry lists Red and Blue, as the source's does.
        var carried = json[json.IndexOf("\"q2\"", StringComparison.Ordinal)..];
        Assert.Contains("Blue", carried, StringComparison.Ordinal);
    }

    [Fact]
    public void RuleDescriber_AConditionOnACarriedForwardQuestion_NamesTheSourceQuestionsChoice()
    {
        // Arrange
        var describer = new SurveyRuleDescriber(Definition(), new ControlsTestLocalizer<SurveyRuleCarriedChoicesTests>());
        var rule = new ConditionRule { Conditions = [new Condition { Source = "q2", Operator = ConditionOperator.Is, Values = ["b"] }] };

        // Act
        var text = describer.Describe(rule);

        // Assert
        Assert.Contains("Blue", text, StringComparison.Ordinal);
    }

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
                            Name = "color",
                            Title = "Color",
                            ControlType = SurveyControlNames.SingleChoice,
                            Choices = [new SurveyChoice { Id = "r", Value = "red", Text = "Red" }, new SurveyChoice { Id = "b", Value = "blue", Text = "Blue" }],
                        },
                        new SurveyQuestion { Id = "q2", Name = "again", Title = "Again", ControlType = SurveyControlNames.SingleChoice, ChoicesFrom = "q1" },
                    ],
                },
            ],
        };
}
