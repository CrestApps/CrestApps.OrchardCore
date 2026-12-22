using CrestApps.OrchardCore.Ach.Models;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Ach.Services;

/// <summary>
/// Moves Nacha files between the originator and its bank: sends the files it makes and receives the bank's return
/// files. The manual transport leaves both to a person, who downloads the file and uploads it to the bank's portal.
/// </summary>
public interface IAchFileTransport
{
    /// <summary>
    /// Gets the transport's name, which settings store.
    /// </summary>
    string Name { get; }

    /// <summary>
    /// Gets the transport's name as people see it.
    /// </summary>
    LocalizedString DisplayName { get; }

    /// <summary>
    /// Sends a file to the bank.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What the transport did with the file.</returns>
    Task<AchTransmissionResult> SendAsync(AchOutgoingFile file, CancellationToken cancellationToken = default);

    /// <summary>
    /// Receives the files the bank sent back since the last call, such as return files.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The files; none for a transport that leaves them to a person.</returns>
    Task<IReadOnlyList<AchIncomingFile>> ReceiveAsync(CancellationToken cancellationToken = default);
}
