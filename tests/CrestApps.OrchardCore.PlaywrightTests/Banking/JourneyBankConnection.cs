using System.Collections.Concurrent;
using CrestApps.OrchardCore.Ach.Models;
using CrestApps.OrchardCore.Ach.Services;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.PlaywrightTests.Banking;

/// <summary>
/// A bank connection for the journeys: it takes every file and remembers its name, and nothing leaves the test.
/// </summary>
internal sealed class JourneyBankConnection : IAchFileTransport
{
    public const string TransportName = "JourneyBank";

    private static readonly ConcurrentQueue<string> _received = [];

    public string Name => TransportName;

    public LocalizedString DisplayName => new(TransportName, "Journey bank");

    /// <summary>
    /// Gets how many times the bank was given a file.
    /// </summary>
    /// <param name="fileName">The name of the file.</param>
    /// <returns>The number of times.</returns>
    public static int CountOf(string fileName)
        => _received.Count(name => name == fileName);

    public Task<AchTransmissionResult> SendAsync(AchTransportOriginator originator, AchOutgoingFile file, CancellationToken cancellationToken = default)
    {
        _received.Enqueue(file.FileName);

        return Task.FromResult(new AchTransmissionResult { Status = AchTransmissionStatus.Transmitted, Reference = "JOURNEY-1" });
    }

    public Task<IReadOnlyList<AchIncomingFile>> ReceiveAsync(AchTransportOriginator originator, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<AchIncomingFile>>([]);

    public Task AcknowledgeAsync(AchTransportOriginator originator, AchIncomingFile file, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}
