using CrestApps.OrchardCore.Conditions;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using CrestApps.OrchardCore.Tests.Surveys.TestSupport;

namespace CrestApps.OrchardCore.Tests.Surveys.Authoring;

/// <summary>
/// The logic overview says how each ending is reached: "ends the survey when always" told an author nothing of an ending
/// only a branch goes to.
/// </summary>
public sealed class SurveyRuleDescriberTests
{
    [Fact]
    public void Describe_TheDefaultEnding_SaysSo()
        => Assert.Equal("“Done” is the default ending.", Describe(new SurveyEnding { Id = "e2", Title = "Done", IsDefault = true }));

    [Theory]
    [InlineData(VisibilityMode.ShowWhen, "“Done” ends the survey when “color” is red.")]
    [InlineData(VisibilityMode.HideWhen, "“Done” ends the survey unless “color” is red.")]
    public void Describe_AnEndingWithACondition_NamesIt(VisibilityMode mode, string expected)
    {
        // Arrange
        var condition = RuntimeSurveys.ShowWhen("q1", ConditionOperator.Is, "red");
        condition.Mode = mode;

        // Act
        var text = Describe(new SurveyEnding { Id = "e2", Title = "Done", Condition = condition });

        // Assert
        Assert.Equal(expected, text);
    }

    [Fact]
    public void Describe_AnEndingWithAFormula_NamesIt()
        => Assert.Equal("“Done” ends the survey when the formula [q1] = 1 is true.", Describe(new SurveyEnding { Id = "e2", Title = "Done", Condition = new SurveyVisibility { Mode = VisibilityMode.ShowWhen, Formula = "[q1] = 1" } }));

    [Theory]
    [InlineData(ConditionMatch.Any, true, "(“color” is red or “color” is blue) and the formula [q1] = 1 is true")]
    [InlineData(ConditionMatch.Any, false, "“color” is red and the formula [q1] = 1 is true")]
    [InlineData(ConditionMatch.All, true, "“color” is red and “color” is blue and the formula [q1] = 1 is true")]
    public void Describe_ARuleAndAFormula_SaysWhichPartsTheOrJoins(ConditionMatch match, bool two, string expected)
    {
        // Arrange
        var rule = new ConditionRule { Match = match, Conditions = [new Condition { Source = "q1", Operator = ConditionOperator.Is, Values = ["red"] }] };

        if (two)
        {
            rule.Conditions.Add(new Condition { Source = "q1", Operator = ConditionOperator.Is, Values = ["blue"] });
        }

        // Act
        var text = new SurveyRuleDescriber(AuthoringDefinitions.TwoPages(), new ControlsTestLocalizer<SurveyRuleDescriberTests>()).Describe(rule, "[q1] = 1");

        // Assert
        Assert.Equal(expected, text);
    }

    [Fact]
    public void Describe_AnEndingABranchGoesTo_SaysItIsReachedFromAPage()
    {
        // Arrange
        var ending = new SurveyEnding { Id = "e2", Title = "Done" };

        // Act
        var text = Describe(ending, definition => definition.Pages[0].Branches.Add(new SurveyBranch { Id = "b1", TargetKind = BranchTargetKind.Ending, TargetId = "e2" }));

        // Assert
        Assert.Equal("“Done” ends the survey only when a page or a quota goes to it.", text);
    }

    [Fact]
    public void Describe_AnEndingNothingGoesTo_SaysNobodyReachesIt()
        => Assert.StartsWith("Nobody reaches “Done”", Describe(new SurveyEnding { Id = "e2", Title = "Done" }), StringComparison.Ordinal);

    private static string Describe(SurveyEnding ending, Action<SurveyDefinition> configure = null)
    {
        var definition = AuthoringDefinitions.TwoPages();
        definition.Endings.Add(ending);
        configure?.Invoke(definition);

        return new SurveyRuleDescriber(definition, new ControlsTestLocalizer<SurveyRuleDescriberTests>()).Describe(ending);
    }
}
