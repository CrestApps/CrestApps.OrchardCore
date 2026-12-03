using CrestApps.OrchardCore.AI.Core.Conversations;
using CrestApps.OrchardCore.AI.Core.Models;
using CrestApps.OrchardCore.Tests.Agent.AIModels;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Conversations;

/// <summary>
/// The simulation test case editor's checks, which moved from the test case driver into
/// <see cref="AITestCaseValidator"/>. These pin what the editor did before the move: the same errors with the same
/// wording on the same fields, and none for a good test case.
/// </summary>
public sealed class AITestCaseValidatorTests
{
    private static readonly PassThroughStringLocalizer<AITestCaseValidatorTests> _localizer = new();

    /// <summary>
    /// A test case with good values has no error, so the editor saves it; an empty version means the current one.
    /// </summary>
    [Fact]
    public void Validate_WhenTheTestCaseIsGood_ReturnsNoError()
    {
        // Arrange
        var testCase = Good();
        testCase.ProfileVersion = null;

        // Act
        var errors = AITestCaseValidator.Validate(testCase, _localizer);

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
        var testCase = new AITestCase
        {
            Name = "",
            ProfileId = " ",
            Scenario = null,
            ProfileVersion = 0,
            MaxTurns = 51,
            PassingScore = -1,
        };

        // Act
        var errors = AITestCaseValidator.Validate(testCase, _localizer);

        // Assert
        Assert.Equal(
            [
                ("Name", "The name is required."),
                ("ProfileId", "Choose the AI profile to test."),
                ("Scenario", "Describe the customer the AI talks to."),
                ("ProfileVersion", "The version must be a positive number, or empty for the current one."),
                ("MaxTurns", "The conversation must have between 1 and 50 customer turns."),
                ("PassingScore", "The passing score must be between 0 and 100."),
            ],
            errors.Select(error => (error.MemberNames.Single(), error.ErrorMessage)));
    }

    /// <summary>
    /// The turns, the version and the passing score keep the editor's limits.
    /// </summary>
    [Theory]
    [InlineData(1, 1, 0, true)]
    [InlineData(50, 7, 100, true)]
    [InlineData(0, 1, 70, false)]
    [InlineData(8, -3, 70, false)]
    [InlineData(8, 1, 101, false)]
    public void Validate_KeepsTheEditorsLimits(int maxTurns, int profileVersion, int passingScore, bool valid)
    {
        // Arrange
        var testCase = Good();
        testCase.MaxTurns = maxTurns;
        testCase.ProfileVersion = profileVersion;
        testCase.PassingScore = passingScore;

        // Act
        var errors = AITestCaseValidator.Validate(testCase, _localizer);

        // Assert
        Assert.Equal(valid, errors.Count == 0);
    }

    private static AITestCase Good()
        => new()
        {
            Name = "Late payment",
            ProfileId = "profile-1",
            Scenario = "A customer who paid late asks to waive the fee.",
            ProfileVersion = 2,
            MaxTurns = 8,
            PassingScore = 70,
        };
}
