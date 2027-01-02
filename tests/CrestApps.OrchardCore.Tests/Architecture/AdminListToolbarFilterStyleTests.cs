using System.Text.RegularExpressions;

namespace CrestApps.OrchardCore.Tests.Architecture;

/// <summary>
/// The admin theme writes the text of every bootstrap-select button in an admin list's dark toolbar in white and expects
/// the button to be transparent. A picker without <c>data-style</c> gets the default <c>btn-theme</c> button, whose
/// background is white in light mode, so its text can't be read. This guard fails when a toolbar filter doesn't pass
/// <c>data-style="btn-sm"</c>, as the filters of Orchard Core's own lists do.
/// </summary>
public sealed class AdminListToolbarFilterStyleTests
{
    // The wrapper every toolbar filter uses. Pickers in forms have another one and keep the default button.
    private static readonly Regex _toolbarFilterRegex = new(
        @"class=""btn-group filter\b",
        RegexOptions.Compiled);

    // A select's opening tag. T["..."] may hold quotes inside a quoted attribute, so it is matched as a whole.
    private static readonly Regex _selectRegex = new(
        @"<select\b(?:""(?:T\[""[^""]*""|[^""])*""|[^"">])*>",
        RegexOptions.Compiled);

    [Fact]
    public void ToolbarFilterPickers_UseTheSmallButtonStyle()
    {
        // Arrange
        var repositoryRoot = FindRepositoryRoot();
        var modulesRoot = Path.Combine(repositoryRoot, "src", "Modules");
        var violations = new List<string>();
        var pickerCount = 0;

        // Act
        foreach (var fullPath in Directory.EnumerateFiles(modulesRoot, "*.cshtml", SearchOption.AllDirectories))
        {
            if (IsBuildOutput(fullPath))
            {
                continue;
            }

            var view = File.ReadAllText(fullPath);

            if (!_toolbarFilterRegex.IsMatch(view))
            {
                continue;
            }

            foreach (Match select in _selectRegex.Matches(view))
            {
                // A plain select isn't turned into a button. A class built in code is a picker's.
                if (!select.Value.Contains("selectpicker", StringComparison.Ordinal)
                    && !select.Value.Contains("class=\"@", StringComparison.Ordinal))
                {
                    continue;
                }

                pickerCount++;

                if (!select.Value.Contains("data-style=\"btn-sm\"", StringComparison.Ordinal))
                {
                    var relativePath = Path.GetRelativePath(repositoryRoot, fullPath).Replace(Path.DirectorySeparatorChar, '/');
                    var line = view.AsSpan(0, select.Index).Count('\n') + 1;

                    violations.Add($"{relativePath}:{line}");
                }
            }
        }

        // Assert
        Assert.True(
            pickerCount > 0,
            "No toolbar filter pickers were found under src/Modules, so the guard would pass vacuously.");
        Assert.True(
            violations.Count == 0,
            "These admin list toolbar filters don't pass data-style=\"btn-sm\", so the admin theme shows them as white " +
            $"text on a white button: {string.Join(", ", violations)}.");
    }

    private static bool IsBuildOutput(string fullPath)
    {
        var normalized = fullPath.Replace(Path.DirectorySeparatorChar, '/');

        return normalized.Contains("/bin/", StringComparison.OrdinalIgnoreCase)
            || normalized.Contains("/obj/", StringComparison.OrdinalIgnoreCase);
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null)
        {
            if (Directory.Exists(Path.Combine(directory.FullName, "src"))
                && Directory.Exists(Path.Combine(directory.FullName, "tests", "CrestApps.OrchardCore.Tests")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("Unable to locate the repository root from the test assembly location.");
    }
}
