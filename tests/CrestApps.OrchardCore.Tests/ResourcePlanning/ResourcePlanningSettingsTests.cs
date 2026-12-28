using System.Text.Json;
using CrestApps.OrchardCore.ResourcePlanning.Models;

namespace CrestApps.OrchardCore.Tests.ResourcePlanning;

/// <summary>
/// The site's default work days: Monday to Friday until days are chosen, and exactly the chosen days after they are saved
/// and read back.
/// </summary>
public sealed class ResourcePlanningSettingsTests
{
    [Fact]
    public void DefaultWorkDays_NoneChosen_AreMondayToFriday()
    {
        // Arrange
        var settings = new ResourcePlanningSettings();

        // Act
        var days = settings.GetDefaultWorkDays();

        // Assert
        Assert.Equal([DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday], days);
    }

    [Fact]
    public void DefaultWorkDays_AShorterWeek_ReadsBackAsSaved()
    {
        // Arrange
        var stored = JsonSerializer.SerializeToNode(new ResourcePlanningSettings { DefaultWorkDays = [DayOfWeek.Monday, DayOfWeek.Tuesday] }, JOptions.Default);

        // Act
        var days = stored.Deserialize<ResourcePlanningSettings>(JOptions.Default).GetDefaultWorkDays();

        // Assert
        Assert.Equal([DayOfWeek.Monday, DayOfWeek.Tuesday], days);
    }
}
