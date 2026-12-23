using CrestApps.OrchardCore.Ach.Models;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Ach.Services;

/// <summary>
/// The transport that leaves the files to a person: a file waits to be downloaded and uploaded to the bank's portal,
/// and the bank's return files are uploaded by hand.
/// </summary>
public sealed class ManualAchFileTransport : IAchFileTransport
{
    /// <summary>
    /// The transport's name.
    /// </summary>
    public const string TransportName = "Manual";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ManualAchFileTransport"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ManualAchFileTransport(IStringLocalizer<ManualAchFileTransport> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public string Name => TransportName;

    /// <inheritdoc />
    public LocalizedString DisplayName => S["Download and upload by hand"];

    /// <inheritdoc />
    public Task<AchTransmissionResult> SendAsync(AchTransportOriginator originator, AchOutgoingFile file, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(file);

        return Task.FromResult(new AchTransmissionResult
        {
            Status = AchTransmissionStatus.AwaitingManualUpload,
        });
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<AchIncomingFile>> ReceiveAsync(AchTransportOriginator originator, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<AchIncomingFile>>([]);

    /// <inheritdoc />
    public Task AcknowledgeAsync(AchTransportOriginator originator, AchIncomingFile file, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}
