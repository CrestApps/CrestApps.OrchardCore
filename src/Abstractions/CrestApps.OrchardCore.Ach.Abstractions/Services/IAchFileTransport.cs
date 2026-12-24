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
    /// <param name="originator">The originator the file is sent for.</param>
    /// <param name="file">The file.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What the transport did with the file.</returns>
    Task<AchTransmissionResult> SendAsync(AchTransportOriginator originator, AchOutgoingFile file, CancellationToken cancellationToken = default);

    /// <summary>
    /// Receives the files the bank sent back to an originator and that were not acknowledged yet, such as return files. A
    /// file is given again on every call until <see cref="AcknowledgeAsync"/> is called for it.
    /// </summary>
    /// <param name="originator">The originator.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The files; none for a transport that leaves them to a person.</returns>
    Task<IReadOnlyList<AchIncomingFile>> ReceiveAsync(AchTransportOriginator originator, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records that a received file was imported and saved, so it is not given again. It is called only after what the
    /// file changed is saved.
    /// </summary>
    /// <param name="originator">The originator.</param>
    /// <param name="file">The file, as <see cref="ReceiveAsync"/> gave it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when the file is acknowledged.</returns>
    Task AcknowledgeAsync(AchTransportOriginator originator, AchIncomingFile file, CancellationToken cancellationToken = default);
}
