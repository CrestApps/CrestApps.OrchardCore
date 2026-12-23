using CrestApps.OrchardCore.Banking.AchOrigination.Core.Services;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Tests.Doubles;

namespace CrestApps.OrchardCore.Tests.AchOrigination;

/// <summary>
/// The entries of ACH files held in memory.
/// </summary>
internal sealed class InMemoryAchOriginatedEntryStore : InMemoryCatalog<AchOriginatedEntry>, IAchOriginatedEntryStore
{
    public Task<IReadOnlyList<AchOriginatedEntry>> ListByTraceNumberAsync(string traceNumber, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<AchOriginatedEntry>>(Entries.Where(entry => entry.TraceNumber == traceNumber).OrderByDescending(entry => entry.CreatedUtc).ToList());

    public Task<IReadOnlyList<string>> ListFileIdsAsync(IReadOnlyCollection<string> traceNumbers, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<string>>(Entries.Where(entry => traceNumbers.Contains(entry.TraceNumber) && !string.IsNullOrEmpty(entry.FileId)).Select(entry => entry.FileId).Distinct().ToList());

    public Task<IReadOnlyList<AchOriginatedEntry>> ListByFileAsync(string fileId, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<AchOriginatedEntry>>(Entries.Where(entry => entry.FileId == fileId).ToList());

    public Task<IReadOnlyList<AchOriginatedEntry>> ListSentAsync(string ownerKind, IReadOnlyCollection<string> ownerIds, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<AchOriginatedEntry>>(Entries.Where(entry => entry.OwnerKind == ownerKind && ownerIds.Contains(entry.OwnerId) && !entry.IsRejected).ToList());

    public Task<bool> UsesBankAccountAsync(string bankAccountId, CancellationToken cancellationToken = default)
        => Task.FromResult(Entries.Any(entry => entry.BankAccountId == bankAccountId));

    public Task<int> CountAsync(AchEntryCountQuery query, CancellationToken cancellationToken = default)
        => Task.FromResult(Entries.Count(entry => entry.ProfileId == query.ProfileId && entry.IsDebit == query.IsDebit && !entry.IsPrenote && !entry.IsRejected
            && !query.ExcludedFileIds.Contains(entry.FileId)
            && (!query.ReturnedOnly || !string.IsNullOrEmpty(entry.ReturnCode))
            && (query.ReturnCodes is null || query.ReturnCodes.Contains(entry.ReturnCode))));
}
