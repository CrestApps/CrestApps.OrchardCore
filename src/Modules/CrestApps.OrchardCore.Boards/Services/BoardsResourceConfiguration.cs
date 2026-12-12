using Microsoft.Extensions.Options;
using OrchardCore.ResourceManagement;

namespace CrestApps.OrchardCore.Boards.Services;

/// <summary>
/// The scripts of the Boards module. The board page's own script and style are shared resources
/// (<see cref="BoardScript"/>, <see cref="BoardStyle"/>) of the Resources module.
/// </summary>
public sealed class BoardsResourceConfiguration : IConfigureOptions<ResourceManagementOptions>
{
    /// <summary>
    /// The script of the board page, in the Resources module.
    /// </summary>
    public const string BoardScript = "crestapps-board";

    /// <summary>
    /// The style of the board page and the board editor, in the Resources module.
    /// </summary>
    public const string BoardStyle = "crestapps-board";

    /// <summary>
    /// The script of the board editor's columns.
    /// </summary>
    public const string BoardEditorScript = "CrestApps.OrchardCore.Boards.Editor";

    private static readonly ResourceManifest _manifest;

    static BoardsResourceConfiguration()
    {
        _manifest = new ResourceManifest();

        _manifest
            .DefineScript(BoardEditorScript)
            .SetUrl(
                "~/CrestApps.OrchardCore.Boards/scripts/board-editor.min.js",
                "~/CrestApps.OrchardCore.Boards/scripts/board-editor.js")
            .SetDependencies("Sortable")
            .SetVersion("1.0.0");
    }

    /// <inheritdoc/>
    public void Configure(ResourceManagementOptions options)
        => options.ResourceManifests.Add(_manifest);
}
