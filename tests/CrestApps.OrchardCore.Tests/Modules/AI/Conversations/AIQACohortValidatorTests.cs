using CrestApps.OrchardCore.AI.Core.Conversations;
using CrestApps.OrchardCore.AI.Core.Models;
using CrestApps.OrchardCore.Tests.Agent.AIModels;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Conversations;

/// <summary>
/// The QA cohort editor's checks, which moved from the QA cohort driver into <see cref="AIQACohortValidator"/>. These pin
/// what the editor did before the move: the same errors with the same wording on the same fields, and none for a good
/// cohort.
/// </summary>
public sealed class AIQACohortValidatorTests
{
    private static readonly PassThroughStringLocalizer<AIQACohortValidatorTests> _localizer = new();

    /// <summary>
    /// A cohort with good values has no error, so the editor saves it.
    /// </summary>
    [Fact]
    public void Validate_WhenTheCohortIsGood_ReturnsNoError()
    {
        // Arrange
        var cohort = Good();

        // Act
        var errors = AIQACohortValidator.Validate(cohort, _localizer);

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
        var cohort = new AIQACohort
        {
            Name = " ",
            ProfileIds = [],
            SamplePercent = 0,
            PassingScore = 101,
        };

        // Act
        var errors = AIQACohortValidator.Validate(cohort, _localizer);

        // Assert
        Assert.Equal(
            [
                ("Name", "The name is required."),
                ("ProfileIds", "Choose at least one AI profile."),
                ("SamplePercent", "The sample must be between 1 and 100 percent."),
                ("PassingScore", "The passing score must be between 0 and 100."),
            ],
            errors.Select(error => (error.MemberNames.Single(), error.ErrorMessage)));
    }

    /// <summary>
    /// The sample and the passing score keep the editor's limits: 1 to 100 percent, and 0 to 100.
    /// </summary>
    [Theory]
    [InlineData(1, 0, true)]
    [InlineData(100, 100, true)]
    [InlineData(101, 70, false)]
    [InlineData(20, -1, false)]
    public void Validate_KeepsTheEditorsLimitsOnTheSampleAndThePassingScore(int samplePercent, int passingScore, bool valid)
    {
        // Arrange
        var cohort = Good();
        cohort.SamplePercent = samplePercent;
        cohort.PassingScore = passingScore;

        // Act
        var errors = AIQACohortValidator.Validate(cohort, _localizer);

        // Assert
        Assert.Equal(valid, errors.Count == 0);
    }

    /// <summary>
    /// A cohort whose only profile ids are blank has no profile. The editor drops blank ids before it checks, so it
    /// asks for a profile instead of saving a cohort that samples nothing.
    /// </summary>
    [Fact]
    public void Validate_WhenEveryProfileIdIsBlank_AsksForAProfile()
    {
        // Arrange
        var cohort = Good();
        cohort.ProfileIds = ["", "  "];

        // Act
        var errors = AIQACohortValidator.Validate(cohort, _localizer);

        // Assert
        var error = Assert.Single(errors);
        Assert.Equal("ProfileIds", error.MemberNames.Single());
    }

    private static AIQACohort Good()
        => new()
        {
            Name = "Support QA",
            ProfileIds = ["profile-1"],
            SamplePercent = 20,
            PassingScore = 70,
        };
}
