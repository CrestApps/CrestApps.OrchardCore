using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Banking.AchOrigination.Services;

namespace CrestApps.OrchardCore.Tests.AchOrigination;

/// <summary>
/// The owner of the test's entries: it records what it is told, as a module that collects by ACH does.
/// </summary>
internal sealed class RecordingAchEntryHandler : IAchEntryHandler
{
    public const string Kind = "TestPayment";

    public string OwnerKind { get; init; } = Kind;

    public List<AchReturnImportResult> Imports { get; } = [];

    public List<(string OwnerId, string Code)> Returned { get; } = [];

    public List<string> Rejected { get; } = [];

    public Task<AchOriginatedEntry> FindUnregisteredAsync(string traceNumber, CancellationToken cancellationToken = default)
        => Task.FromResult<AchOriginatedEntry>(null);

    public Task<string> ReturnAsync(AchOriginatedEntry entry, AchReturnItem item, CancellationToken cancellationToken = default)
    {
        Returned.Add((entry.OwnerId, item.Code));

        return Task.FromResult<string>(null);
    }

    public Task RejectAsync(AchOriginatedFile file, IReadOnlyList<AchOriginatedEntry> entries, CancellationToken cancellationToken = default)
    {
        Rejected.AddRange(entries.Select(entry => entry.OwnerId));

        return Task.CompletedTask;
    }

    public Task ImportedAsync(AchReturnImportResult result, string actor, CancellationToken cancellationToken = default)
    {
        Imports.Add(result);

        return Task.CompletedTask;
    }
}
