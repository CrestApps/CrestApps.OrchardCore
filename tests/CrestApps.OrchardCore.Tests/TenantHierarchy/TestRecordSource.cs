using System.Security.Claims;
using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Records;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Tests.TenantHierarchy;

/// <summary>
/// A kind of record with a few records, some of which the user may not see.
/// </summary>
internal sealed class TestRecordSource : IRecordSource
{
    private readonly Dictionary<string, string> _titles;

    public TestRecordSource(string kind, params (string Id, string Title)[] records)
    {
        Kind = kind;
        _titles = records.ToDictionary(record => record.Id, record => record.Title, StringComparer.Ordinal);
    }

    public string Kind { get; }

    [JsonIgnore]
    public LocalizationSource DisplayName => LocalizationSource.Create<TestRecordSource>("Contract");

    public HashSet<string> Hidden { get; } = new(StringComparer.Ordinal);

    public Task<bool> CanSearchAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default)
        => Task.FromResult(true);

    public Task<bool> CanViewAsync(ClaimsPrincipal user, string id, CancellationToken cancellationToken = default)
        => Task.FromResult(!Hidden.Contains(id));

    public Task<IReadOnlyList<RecordSummary>> SearchAsync(RecordSearch search, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<RecordSummary>>([]);

    public Task<IReadOnlyDictionary<string, RecordSummary>> GetSummariesAsync(IReadOnlyCollection<string> ids, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyDictionary<string, RecordSummary>>(ids
            .Where(_titles.ContainsKey)
            .ToDictionary(id => id, id => new RecordSummary { Id = id, Title = _titles[id], AdminUrl = $"/Admin/contracts/{id}" }, StringComparer.Ordinal));
}
