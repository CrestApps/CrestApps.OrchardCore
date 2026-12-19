using CrestApps.OrchardCore.AI.FileTransfer.Core.ViewModels;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;

namespace CrestApps.OrchardCore.AI.FileTransfer.Core.Drivers;

/// <summary>
/// Reads the folder an FTP or SFTP MCP resource reads under, as the resource editors post it.
/// </summary>
public static class RemoteResourceFolder
{
    /// <summary>
    /// Validates and normalizes a posted folder.
    /// </summary>
    /// <param name="context">The editor context, which receives an error for a folder that climbs out of itself.</param>
    /// <param name="model">The posted folder.</param>
    /// <param name="prefix">The prefix of the editor.</param>
    /// <param name="localizer">The localizer of the message.</param>
    /// <returns>The folder to store, starting with <c>/</c>, or <see langword="null"/> for the server's root.</returns>
    public static string Apply(UpdateEditorContext context, RemoteResourceFolderViewModel model, string prefix, IStringLocalizer localizer)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(localizer);

        var value = model?.RootPath?.Trim().Replace('\\', '/');

        if (string.IsNullOrEmpty(value) || value == "/")
        {
            return null;
        }

        var segments = value.Split('/', StringSplitOptions.RemoveEmptyEntries);

        // CrestApps.Core refuses these when the resource is read; refusing them here tells the administrator now.
        if (segments.Any(segment => segment.Trim().Trim('.').Length == 0))
        {
            context.Updater.ModelState.AddModelError(
                string.IsNullOrEmpty(prefix) ? nameof(model.RootPath) : prefix + "." + nameof(model.RootPath),
                localizer["A folder name can't be made only of dots or spaces."]);

            return null;
        }

        return "/" + string.Join('/', segments);
    }
}
