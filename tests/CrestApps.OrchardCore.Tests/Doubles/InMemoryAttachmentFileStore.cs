using CrestApps.OrchardCore.Attachments.Core.Services;

namespace CrestApps.OrchardCore.Tests.Doubles;

/// <summary>
/// Keeps the bytes of attachments in memory.
/// </summary>
internal sealed class InMemoryAttachmentFileStore : IAttachmentFileStore
{
    public Dictionary<string, byte[]> Files { get; } = new(StringComparer.Ordinal);

    public Task WriteAsync(string attachmentId, ReadOnlyMemory<byte> content, CancellationToken cancellationToken = default)
    {
        Files[attachmentId] = content.ToArray();

        return Task.CompletedTask;
    }

    public Task<byte[]> ReadAsync(string attachmentId, CancellationToken cancellationToken = default)
        => Task.FromResult(Files.GetValueOrDefault(attachmentId));

    public Task<bool> DeleteAsync(string attachmentId, CancellationToken cancellationToken = default)
        => Task.FromResult(Files.Remove(attachmentId));
}
