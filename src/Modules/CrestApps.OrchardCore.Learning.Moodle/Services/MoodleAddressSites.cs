using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Moodle.Core.Addresses;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Records;
using Microsoft.AspNetCore.Http;

namespace CrestApps.OrchardCore.Learning.Moodle.Services;

/// <summary>
/// Finds which of the Moodle sites that moved here an address belongs to, and what became of the records it names.
/// </summary>
public sealed class MoodleAddressSites
{
    private const int MaxSources = 100;

    private readonly IMoodleSourceStore _sources;
    private readonly IImportLedger _ledger;
    private IReadOnlyList<string> _systems = [];

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleAddressSites"/> class.
    /// </summary>
    /// <param name="sources">The Moodle sites.</param>
    /// <param name="ledger">What became of their records.</param>
    public MoodleAddressSites(
        IMoodleSourceStore sources,
        IImportLedger ledger)
    {
        _sources = sources;
        _ledger = ledger;
    }

    /// <summary>
    /// Reads an address. What is looked up afterwards is looked up in the site it belongs to.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>What it leads to, or <see langword="null"/> when no site that moved here had such an address.</returns>
    public async Task<MoodleAddress> ReadAsync(HttpRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var (_, sources) = await _sources.PageNewestAsync(0, MaxSources, cancellationToken);

        // The Moodle may have been on this host or another one, at its top or in a folder, which the site here may have
        // taken over as its own prefix. What fits best wins.
        var matches = sources
            .Where(source => source.GetSourceSystem() is not null)
            .Select(source => Match(source, request))
            .Where(match => match.Address is not null)
            .ToList();

        if (matches.Count == 0)
        {
            return null;
        }

        var rank = matches.Min(match => match.Rank);
        var best = matches.Where(match => match.Rank == rank).ToList();

        _systems = [.. best.Select(match => match.System).Distinct(StringComparer.Ordinal)];

        return best[0].Address;
    }

    /// <summary>
    /// Finds what became of a record.
    /// </summary>
    /// <param name="kind">The kind of record.</param>
    /// <param name="id">Its number in Moodle, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The entry, or <see langword="null"/> when there is none, or when two sites have a record of that number.</returns>
    public Task<ImportLedgerEntry> FindAsync(string kind, string id, CancellationToken cancellationToken = default)
        => string.IsNullOrEmpty(id)
            ? Task.FromResult<ImportLedgerEntry>(null)
            : FindAsync(async system => (await _ledger.FindAsync([new ExternalRecordKey(system, kind, id)], cancellationToken: cancellationToken)).Values.FirstOrDefault());

    /// <summary>
    /// Finds what became of a record by another name of it.
    /// </summary>
    /// <param name="alias">The name, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The entry, or <see langword="null"/> when there is none, or when two sites have a record of that name.</returns>
    public Task<ImportLedgerEntry> FindByAliasAsync(string alias, CancellationToken cancellationToken = default)
        => string.IsNullOrEmpty(alias)
            ? Task.FromResult<ImportLedgerEntry>(null)
            : FindAsync(system => _ledger.FindByAliasAsync(system, alias, cancellationToken));

    private async Task<ImportLedgerEntry> FindAsync(Func<string, Task<ImportLedgerEntry>> find)
    {
        ImportLedgerEntry found = null;

        foreach (var system in _systems)
        {
            if (await find(system) is not { } entry)
            {
                continue;
            }

            if (found is not null)
            {
                return null;
            }

            found = entry;
        }

        return found;
    }

    private static (int Rank, string System, MoodleAddress Address) Match(MoodleSource source, HttpRequest request)
    {
        var root = Uri.TryCreate(source.WwwRoot, UriKind.Absolute, out var address) ? address : null;
        var folder = new PathString(root?.AbsolutePath.TrimEnd('/') is { Length: > 0 } path ? path : null);
        var isHost = root is not null && string.Equals(root.Host, request.Host.Host, StringComparison.OrdinalIgnoreCase);
        var system = source.GetSourceSystem();

        if (root is not null)
        {
            if (request.PathBase.Add(request.Path).StartsWithSegments(folder, out var below) && MoodleAddressReader.Read(below, request.Query) is { } whole)
            {
                return (isHost ? 0 : 1, system, whole);
            }

            if (request.Path.StartsWithSegments(folder, out below) && MoodleAddressReader.Read(below, request.Query) is { } own)
            {
                return (isHost ? 0 : 1, system, own);
            }
        }

        return (2, system, MoodleAddressReader.Read(request.Path, request.Query));
    }
}
