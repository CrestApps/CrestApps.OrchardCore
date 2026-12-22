using CrestApps.OrchardCore.Banking.AchOrigination.Core.Services;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Tests.Doubles;

namespace CrestApps.OrchardCore.Tests.AchOrigination;

/// <summary>
/// Returns and notices of change held in memory.
/// </summary>
internal sealed class InMemoryAchReturnItemStore : InMemoryCatalog<AchReturnItem>, IAchReturnItemStore
{
    public Task<AchReturnItem> ReloadAsync(string id, CancellationToken cancellationToken = default)
        => Task.FromResult(Entries.FirstOrDefault(item => item.ItemId == id));

    public Task<IReadOnlyList<AchReturnItem>> ListAboutAsync(AchReturnItemKind kind, string traceNumber, string code, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<AchReturnItem>>(Entries.Where(item => item.Kind == kind && item.TraceNumber == traceNumber && item.Code == code).ToList());

    public Task<IReadOnlyList<AchReturnItem>> ListByTraceNumbersAsync(IReadOnlyCollection<string> traceNumbers, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<AchReturnItem>>(Entries.Where(item => traceNumbers.Contains(item.TraceNumber)).ToList());

    public Task<bool> HasForFileAsync(string fileId, CancellationToken cancellationToken = default)
        => Task.FromResult(Entries.Any(item => item.FileId == fileId));

    public Task<IReadOnlyList<string>> ListPendingIdsAsync(CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<string>>(Entries.Where(item => item.Status == AchReturnItemStatus.Pending).Select(item => item.ItemId).ToList());

    public Task<(int Count, IReadOnlyList<AchReturnItem> Items)> ListPageAsync(AchReturnItemQuery query, int skip, int take, CancellationToken cancellationToken = default)
        => Task.FromResult<(int, IReadOnlyList<AchReturnItem>)>((Entries.Count, Entries.Skip(skip).Take(take).ToList()));
}
