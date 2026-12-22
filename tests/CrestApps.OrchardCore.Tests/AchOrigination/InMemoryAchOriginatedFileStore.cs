using CrestApps.OrchardCore.Banking.AchOrigination.Core.Services;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Tests.Doubles;

namespace CrestApps.OrchardCore.Tests.AchOrigination;

/// <summary>
/// The ACH file registry held in memory.
/// </summary>
internal sealed class InMemoryAchOriginatedFileStore : InMemoryCatalog<AchOriginatedFile>, IAchOriginatedFileStore
{
    public Task<AchOriginatedFile> ReloadAsync(string id, CancellationToken cancellationToken = default)
        => Task.FromResult(Entries.FirstOrDefault(file => file.ItemId == id));

    public Task<AchOriginatedFile> FindByGroupAsync(string ownerKind, string groupId, CancellationToken cancellationToken = default)
        => Task.FromResult(Entries.LastOrDefault(file => file.OwnerKind == ownerKind && file.GroupId == groupId && file.Status != AchFileStatus.Rejected));

    public Task<AchOriginatedFile> FindRejectedByGroupAsync(string ownerKind, string groupId, CancellationToken cancellationToken = default)
        => Task.FromResult(Entries.LastOrDefault(file => file.OwnerKind == ownerKind && file.GroupId == groupId && file.Status == AchFileStatus.Rejected));

    public Task<IReadOnlyList<AchOriginatedFile>> ListByDayAsync(string originKey, DateOnly creationDate, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<AchOriginatedFile>>(Entries.Where(file => file.OriginKey == originKey && file.CreationDate == creationDate).ToList());

    public Task<bool> HasContentAsync(string contentHash, CancellationToken cancellationToken = default)
        => Task.FromResult(Entries.Any(file => file.ContentHash == contentHash));

    public Task<IReadOnlyList<string>> ListUnsentIdsAsync(string profileId, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<string>>(Entries.Where(file => file.ProfileId == profileId && file.Status is (AchFileStatus.Created or AchFileStatus.Transmitting)).Select(file => file.ItemId).ToList());

    public Task<IReadOnlyList<AchOriginatedFile>> ListWaitingAsync(string ownerKind, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<AchOriginatedFile>>(Entries.Where(file => file.OwnerKind == ownerKind && file.Status == AchFileStatus.Created).OrderBy(file => file.CreatedUtc).ToList());

    public Task<bool> UsesProfileAsync(string profileId, CancellationToken cancellationToken = default)
        => Task.FromResult(Entries.Any(file => file.ProfileId == profileId));

    public Task<(int Count, IReadOnlyList<AchOriginatedFile> Files)> ListPageAsync(AchOriginatedFileQuery query, int skip, int take, CancellationToken cancellationToken = default)
        => Task.FromResult<(int, IReadOnlyList<AchOriginatedFile>)>((Entries.Count, Entries.Skip(skip).Take(take).ToList()));
}
