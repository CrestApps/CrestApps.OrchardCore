using System.Text.Json.Nodes;

namespace CrestApps.OrchardCore.Tests.ProfessionalServices;

/// <summary>
/// The admin dashboard the Professional Services recipe sets up: its widgets tile Orchard Core's dashboard grid, six columns wide on a
/// large screen, without leaving a hole.
/// </summary>
public sealed class ProfessionalServicesDashboardTests
{
    // The columns of Orchard Core's dashboard grid on a screen 1400 pixels wide or more.
    private const int Columns = 6;

    [Fact]
    public void ProfessionalServicesDashboard_WidgetsFillTheGridWithoutHoles()
    {
        // Arrange
        var widgets = DashboardWidgets();

        // Act
        var grid = Place(widgets, out var placed);

        // Assert
        Assert.Equal(12, widgets.Count);
        Assert.All(widgets, widget => Assert.InRange(widget.Width, 1, Columns));
        Assert.Equal(widgets.Count, placed);

        for (var row = 0; row < grid.Count; row++)
        {
            for (var column = 0; column < Columns; column++)
            {
                Assert.True(grid[row][column] is not null, $"The dashboard has a hole at row {row + 1}, column {column + 1}.");
            }
        }
    }

    [Fact]
    public void ProfessionalServicesDashboard_StartsWithTheKpisAcrossTheWholeWidth()
    {
        // Arrange
        var widgets = DashboardWidgets();

        // Act
        var first = widgets[0];

        // Assert
        Assert.Equal("Professional services KPIs", first.Title);
        Assert.Equal(Columns, first.Width);
    }

    // Places the widgets as the browser does: in the order of their position, each in the first free cells from where
    // the one before it went (CSS grid's sparse auto-placement).
    private static List<string[]> Place(IReadOnlyList<DashboardWidget> widgets, out int placed)
    {
        var grid = new List<string[]>();
        var cursorRow = 0;
        var cursorColumn = 0;
        placed = 0;

        foreach (var widget in widgets)
        {
            while (true)
            {
                if (cursorColumn + widget.Width > Columns)
                {
                    cursorRow++;
                    cursorColumn = 0;

                    continue;
                }

                if (IsFree(grid, cursorRow, cursorColumn, widget))
                {
                    for (var row = cursorRow; row < cursorRow + widget.Height; row++)
                    {
                        while (grid.Count <= row)
                        {
                            grid.Add(new string[Columns]);
                        }

                        for (var column = cursorColumn; column < cursorColumn + widget.Width; column++)
                        {
                            grid[row][column] = widget.Title;
                        }
                    }

                    placed++;

                    break;
                }

                cursorColumn++;
            }
        }

        return grid;
    }

    private static bool IsFree(List<string[]> grid, int top, int left, DashboardWidget widget)
    {
        for (var row = top; row < top + widget.Height && row < grid.Count; row++)
        {
            for (var column = left; column < left + widget.Width; column++)
            {
                if (grid[row][column] is not null)
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static List<DashboardWidget> DashboardWidgets()
        => ReadRecipe()["steps"].AsArray()
            .OfType<JsonObject>()
            .Where(step => string.Equals(step["name"]?.GetValue<string>(), "Content", StringComparison.OrdinalIgnoreCase))
            .SelectMany(step => step["data"].AsArray().OfType<JsonObject>())
            .Where(item => item["DashboardPart"] is JsonObject)
            .Select(item => new DashboardWidget(
                item["TitlePart"]["Title"].GetValue<string>(),
                item["DashboardPart"]["Position"].GetValue<double>(),
                item["DashboardPart"]["Width"].GetValue<int>(),
                item["DashboardPart"]["Height"].GetValue<int>()))
            .OrderBy(widget => widget.Position)
            .ToList();

    private static JsonObject ReadRecipe()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "CrestApps.OrchardCore.slnx")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);

        var path = Path.Combine(directory.FullName, "src", "Modules", "CrestApps.OrchardCore.ProfessionalServices", "Recipes", "professional-services.recipe.json");

        return JsonNode.Parse(File.ReadAllText(path)).AsObject();
    }

    private sealed record DashboardWidget(string Title, double Position, int Width, int Height);
}
