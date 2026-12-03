using CrestApps.OrchardCore.AI.Core.Conversations;
using CrestApps.OrchardCore.AI.Core.Models;
using CrestApps.OrchardCore.Tests.Agent.AIModels;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Conversations;

/// <summary>
/// The alert rule editor's checks and its "check a changed rule at once" rule, which moved from the alert rule driver
/// into <see cref="AIAlertRuleValidator"/>. These pin what the editor did before the move: the same errors with the
/// same wording on the same fields, none for a good rule, and a new check only when what the rule watches changes.
/// </summary>
public sealed class AIAlertRuleValidatorTests
{
    private static readonly DateTime _checked = new(2026, 11, 1, 12, 0, 0, DateTimeKind.Utc);

    private static readonly PassThroughStringLocalizer<AIAlertRuleValidatorTests> _localizer = new();

    /// <summary>
    /// A rule with good values has no error, so the editor saves it.
    /// </summary>
    [Fact]
    public void Validate_WhenTheRuleIsGood_ReturnsNoError()
    {
        // Arrange
        var rule = Good();

        // Act
        var errors = AIAlertRuleValidator.Validate(rule, _localizer);

        // Assert
        Assert.Empty(errors);
    }

    /// <summary>
    /// Each bad value gives the editor's error, worded as before and named after the field it belongs to.
    /// </summary>
    [Fact]
    public void Validate_WhenEveryValueIsBad_ReturnsTheEditorsErrorsOnTheirFields()
    {
        // Arrange
        var rule = Good();
        rule.Name = "   ";
        rule.WindowMinutes = 0;
        rule.CheckEveryMinutes = 1441;
        rule.MinimumSampleSize = -1;

        // Act
        var errors = AIAlertRuleValidator.Validate(rule, _localizer);

        // Assert
        Assert.Equal(
            [
                ("Name", "The name is required."),
                ("WindowMinutes", "The window must be between 1 minute and 30 days."),
                ("CheckEveryMinutes", "Check between every minute and once a day."),
                ("MinimumSampleSize", "The minimum sample cannot be negative."),
            ],
            errors.Select(error => (error.MemberNames.Single(), error.ErrorMessage)));
    }

    /// <summary>
    /// The window and the interval keep the editor's limits: 1 minute to 30 days, and every minute to once a day.
    /// </summary>
    [Theory]
    [InlineData(1, 1, true)]
    [InlineData(43200, 1440, true)]
    [InlineData(43201, 1440, false)]
    [InlineData(60, 0, false)]
    public void Validate_KeepsTheEditorsLimitsOnTheWindowAndTheInterval(int windowMinutes, int checkEveryMinutes, bool valid)
    {
        // Arrange
        var rule = Good();
        rule.WindowMinutes = windowMinutes;
        rule.CheckEveryMinutes = checkEveryMinutes;

        // Act
        var errors = AIAlertRuleValidator.Validate(rule, _localizer);

        // Assert
        Assert.Equal(valid, errors.Count == 0);
    }

    /// <summary>
    /// A change to the metric, condition, threshold or profile makes the rule due for a check at once.
    /// </summary>
    [Theory]
    [InlineData("metric")]
    [InlineData("condition")]
    [InlineData("threshold")]
    [InlineData("profile")]
    public void ResetCheckWhenWatchChanged_WhenWhatTheRuleWatchesChanges_ClearsTheLastCheck(string change)
    {
        // Arrange
        var rule = Good();
        var watched = AIAlertRuleValidator.GetWatched(rule);

        switch (change)
        {
            case "metric":
                rule.Metric = AIConversationMetric.ResolutionRate;
                break;
            case "condition":
                rule.Condition = AIConversationAlertCondition.Below;
                break;
            case "threshold":
                rule.Threshold = 0.5;
                break;
            default:
                rule.ProfileId = "profile-2";
                break;
        }

        // Act
        AIAlertRuleValidator.ResetCheckWhenWatchChanged(rule, watched);

        // Assert
        Assert.Null(rule.LastCheckedUtc);
    }

    /// <summary>
    /// A change to anything else, such as the name, the window or the emails, keeps the last check.
    /// </summary>
    [Fact]
    public void ResetCheckWhenWatchChanged_WhenOnlyOtherFieldsChange_KeepsTheLastCheck()
    {
        // Arrange
        var rule = Good();
        var watched = AIAlertRuleValidator.GetWatched(rule);
        rule.Name = "Renamed";
        rule.WindowMinutes = 120;
        rule.CheckEveryMinutes = 15;
        rule.MinimumSampleSize = 3;
        rule.NotifyEmails = "ops@example.com";

        // Act
        AIAlertRuleValidator.ResetCheckWhenWatchChanged(rule, watched);

        // Assert
        Assert.Equal(_checked, rule.LastCheckedUtc);
    }

    private static AIAlertRule Good()
        => new()
        {
            Name = "QA failures",
            Metric = AIConversationMetric.QAFailureRate,
            Condition = AIConversationAlertCondition.Above,
            Threshold = 0.2,
            ProfileId = "profile-1",
            WindowMinutes = 60,
            CheckEveryMinutes = 5,
            MinimumSampleSize = 10,
            LastCheckedUtc = _checked,
        };
}
