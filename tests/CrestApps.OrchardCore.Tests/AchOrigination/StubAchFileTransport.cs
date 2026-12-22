using CrestApps.OrchardCore.Ach.Models;
using CrestApps.OrchardCore.Ach.Services;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Tests.AchOrigination;

/// <summary>
/// A way to send files that answers what the test tells it and counts what it was given.
/// </summary>
internal sealed class StubAchFileTransport : IAchFileTransport
{
    public const string TransportName = "Stub";

    private int _calls;

    public string Name => TransportName;

    public LocalizedString DisplayName => new(TransportName, "Bank connection");

    public int Calls => _calls;

    public TimeSpan Delay { get; set; }

    public Exception Failure { get; set; }

    public AchTransmissionResult Answer { get; set; } = new() { Status = AchTransmissionStatus.Transmitted, Reference = "REF-1" };

    public List<AchIncomingFile> Waiting { get; } = [];

    public async Task<AchTransmissionResult> SendAsync(AchOutgoingFile file, CancellationToken cancellationToken = default)
    {
        Interlocked.Increment(ref _calls);

        if (Delay > TimeSpan.Zero)
        {
            await Task.Delay(Delay, cancellationToken);
        }

        return Failure is null ? Answer : throw Failure;
    }

    public Task<IReadOnlyList<AchIncomingFile>> ReceiveAsync(CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<AchIncomingFile>>(Waiting);
}
