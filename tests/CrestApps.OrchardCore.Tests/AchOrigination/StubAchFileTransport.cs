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

    /// <summary>
    /// Gets or sets what happens once the bank has the file, before the transport says so.
    /// </summary>
    public Func<Task> OnSent { get; set; }

    public AchTransmissionResult Answer { get; set; } = new() { Status = AchTransmissionStatus.Transmitted, Reference = "REF-1" };

    public List<AchIncomingFile> Waiting { get; } = [];

    public List<AchTransportOriginator> Originators { get; } = [];

    public List<string> Acknowledged { get; } = [];

    public async Task<AchTransmissionResult> SendAsync(AchTransportOriginator originator, AchOutgoingFile file, CancellationToken cancellationToken = default)
    {
        Interlocked.Increment(ref _calls);

        lock (Originators)
        {
            Originators.Add(originator);
        }

        if (Delay > TimeSpan.Zero)
        {
            await Task.Delay(Delay, cancellationToken);
        }

        if (OnSent is not null)
        {
            await OnSent();
        }

        return Failure is null ? Answer : throw Failure;
    }

    public Task<IReadOnlyList<AchIncomingFile>> ReceiveAsync(AchTransportOriginator originator, CancellationToken cancellationToken = default)
    {
        Originators.Add(originator);

        return Failure is null ? Task.FromResult<IReadOnlyList<AchIncomingFile>>(Waiting.ToList()) : throw Failure;
    }

    public Task AcknowledgeAsync(AchTransportOriginator originator, AchIncomingFile file, CancellationToken cancellationToken = default)
    {
        Acknowledged.Add(file.Key);

        return Task.CompletedTask;
    }
}
