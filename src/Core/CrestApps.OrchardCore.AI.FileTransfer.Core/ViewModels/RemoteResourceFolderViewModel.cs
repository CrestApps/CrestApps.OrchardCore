namespace CrestApps.OrchardCore.AI.FileTransfer.Core.ViewModels;

/// <summary>
/// The folder on an FTP or SFTP server that an MCP resource reads under.
/// </summary>
public class RemoteResourceFolderViewModel
{
    /// <summary>
    /// Gets or sets the folder, such as <c>/public/reports</c>. Blank reads from the server's root.
    /// </summary>
    public string RootPath { get; set; }
}
