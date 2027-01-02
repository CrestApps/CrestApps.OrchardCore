namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// The folders of modules that hold starter designs.
/// </summary>
public sealed class ThemeStarterDesignOptions
{
    private readonly List<string> _folders = [];

    /// <summary>
    /// Gets the folders, as paths of the application, such as <c>Areas/My.Module/StarterDesigns</c>.
    /// </summary>
    public IReadOnlyList<string> Folders => _folders;

    /// <summary>
    /// Adds a folder with one folder for each design. That holds a <c>design.json</c> with the texts and parameters, a
    /// <c>.liquid</c> file for each template, named after its shape, and one or more <c>.css</c> files, which become one
    /// stylesheet. What is in a folder named <c>Shared</c> belongs to every design next to it that has no file by the same
    /// name.
    /// </summary>
    /// <param name="moduleId">The identifier of the module.</param>
    /// <param name="folder">The folder in the module.</param>
    public ThemeStarterDesignOptions AddFolder(string moduleId, string folder = "StarterDesigns")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(moduleId);
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);

        _folders.Add($"Areas/{moduleId}/{folder.Trim('/')}");

        return this;
    }
}
