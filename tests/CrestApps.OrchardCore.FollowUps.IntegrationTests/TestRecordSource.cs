using System.Collections.Concurrent;
using System.Security.Claims;
using CrestApps.OrchardCore.Records;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.FollowUps.IntegrationTests;

/// <summary>
/// The made-up records: every id is one, until a test deletes it.
/// </summary>
public sealed class TestRecordSource : IRecordSource
{
    private static readonly ConcurrentDictionary<string, bool> _deleted = new(StringComparer.Ordinal);

    /// <inheritdoc/>
    public string Kind => TestRecordAccess.RecordKind;

    /// <inheritdoc/>
    public LocalizationSource DisplayName { get; } = LocalizationSource.Create<TestRecordSource>("Test record");

    /// <summary>
    /// Deletes a record.
    /// </summary>
    /// <param name="id">The record's id.</param>
    public static void Delete(string id)
        => _deleted[id] = true;

    /// <summary>
    /// Gets whether a record was deleted.
    /// </summary>
    /// <param name="id">The record's id.</param>
    /// <returns>Whether it was.</returns>
    public static bool IsDeleted(string id)
        => _deleted.ContainsKey(id);

    /// <inheritdoc/>
    public Task<bool> CanSearchAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default)
        => Task.FromResult(false);

    /// <inheritdoc/>
    public Task<IReadOnlyList<RecordSummary>> SearchAsync(RecordSearch search, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<RecordSummary>>([]);

    /// <inheritdoc/>
    public Task<IReadOnlyDictionary<string, RecordSummary>> GetSummariesAsync(IReadOnlyCollection<string> ids, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyDictionary<string, RecordSummary>>(ids
            .Where(id => !IsDeleted(id))
            .ToDictionary(id => id, id => new RecordSummary { Id = id, Title = $"{Kind}:{id}" }, StringComparer.Ordinal));
}
