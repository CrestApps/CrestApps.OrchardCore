using CrestApps.OrchardCore.Banking.AchOrigination.Core.Services;

namespace CrestApps.OrchardCore.Tests.AchOrigination;

/// <summary>
/// The contents of ACH files held in memory.
/// </summary>
internal sealed class InMemoryAchFileContentStore : IAchFileContentStore
{
    public Dictionary<string, byte[]> Contents { get; } = new(StringComparer.Ordinal);

    public Task WriteAsync(string fileId, byte[] content)
    {
        Contents[fileId] = content;

        return Task.CompletedTask;
    }

    public Task<byte[]> ReadAsync(string fileId, CancellationToken cancellationToken = default)
        => Task.FromResult(Contents.GetValueOrDefault(fileId));
}
