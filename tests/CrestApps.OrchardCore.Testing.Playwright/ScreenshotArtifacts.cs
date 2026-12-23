using System.Text.RegularExpressions;

namespace CrestApps.OrchardCore.Testing.Playwright;

/// <summary>
/// Where browser tests save the screenshots a reviewer looks at, so a pull request's UX review can see every screen it
/// changed at every viewport. CI uploads the folder as a build artifact.
/// </summary>
public static partial class ScreenshotArtifacts
{
    /// <summary>
    /// The environment variable that names the folder; by default it is <c>playwright-artifacts</c> beside the tests.
    /// </summary>
    public const string FolderVariable = "CRESTAPPS_PLAYWRIGHT_ARTIFACTS";

    /// <summary>
    /// Gets the folder screenshots are saved in.
    /// </summary>
    public static string Folder
        => Environment.GetEnvironmentVariable(FolderVariable) is { Length: > 0 } folder
            ? folder
            : Path.Combine(AppContext.BaseDirectory, "playwright-artifacts");

    /// <summary>
    /// Returns the path of a screenshot, made safe for a file name, and creates the folder.
    /// </summary>
    /// <param name="name">The screenshot's name, such as the page and the viewport.</param>
    /// <returns>The path of a PNG file.</returns>
    public static string PathFor(string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);

        Directory.CreateDirectory(Folder);

        return Path.Combine(Folder, UnsafeCharacters().Replace(name, "-").Trim('-') + ".png");
    }

    [GeneratedRegex("[^A-Za-z0-9._-]+")]
    private static partial Regex UnsafeCharacters();
}
