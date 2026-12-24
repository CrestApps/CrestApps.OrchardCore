using CrestApps.OrchardCore.Workforce.ContactCenter.TimeTracking;

namespace CrestApps.OrchardCore.Tests.Workforce.ContactCenter;

/// <summary>
/// How the Contact Center Stages page saves the stage of each agent state and reason, which moved from
/// <c>ContactCenterTimeStagesController</c> into <see cref="ContactCenterTimeStageMapping"/>. These pin what the page did
/// before the move: a row with an existing stage is mapped to it; a row with no stage or a stage that no longer exists
/// stops being tracked; a row without a name is skipped; and rows not on the form stay as they were.
/// </summary>
public sealed class ContactCenterTimeStageMappingTests
{
    private static readonly HashSet<string> _stageIds = new(StringComparer.Ordinal) { "stage-talk", "stage-break" };

    /// <summary>
    /// Each row is mapped to its existing stage, or stops being tracked; rows not posted are kept.
    /// </summary>
    [Fact]
    public void Apply_MapsExistingStagesAndStopsTrackingTheRest()
    {
        // Arrange
        var target = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["OnCall"] = "stage-old",
            ["Lunch"] = "stage-break",
            ["Training"] = "stage-talk",
            ["NotPosted"] = "stage-talk",
        };

        // Act
        ContactCenterTimeStageMapping.Apply(
            target,
            [
                ("OnCall", "stage-talk"),
                ("Lunch", ""),
                ("Training", "stage-deleted"),
                ("Meeting", "stage-break"),
                ("", "stage-talk"),
                (null, "stage-talk"),
            ],
            _stageIds);

        // Assert
        Assert.Equal(
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["OnCall"] = "stage-talk",
                ["Meeting"] = "stage-break",
                ["NotPosted"] = "stage-talk",
            },
            target);
    }

    /// <summary>
    /// No rows change nothing.
    /// </summary>
    [Fact]
    public void Apply_WhenNoRowIsPosted_ChangesNothing()
    {
        // Arrange
        var target = new Dictionary<string, string>(StringComparer.Ordinal) { ["OnCall"] = "stage-talk" };

        // Act
        ContactCenterTimeStageMapping.Apply(target, null, _stageIds);

        // Assert
        Assert.Equal("stage-talk", Assert.Single(target).Value);
    }
}
