using System.Globalization;
using CrestApps.OrchardCore.Projects.Controllers;

namespace CrestApps.OrchardCore.Tests.Projects;

/// <summary>
/// The Log Time page of a task offers a start that is never in the future, since time can't be recorded ahead.
/// </summary>
public sealed class ProjectTaskTimeDefaultsTests
{
    [Theory]
    [InlineData("2026-12-15T14:30:00", "2026-12-15T09:00:00")]
    [InlineData("2026-12-15T10:00:00", "2026-12-15T09:00:00")]
    [InlineData("2026-12-15T09:40:00", "2026-12-15T08:30:00")]
    [InlineData("2026-12-15T00:57:00", "2026-12-14T23:45:00")]
    public void DefaultStart_EndsBeforeNow(string now, string expected)
    {
        // Arrange
        var local = DateTime.Parse(now, CultureInfo.InvariantCulture);

        // Act
        var start = ProjectTaskTimeController.DefaultStart(local);

        // Assert
        Assert.Equal(DateTime.Parse(expected, CultureInfo.InvariantCulture), start);
        Assert.True(start.AddHours(1) <= local);
    }
}
