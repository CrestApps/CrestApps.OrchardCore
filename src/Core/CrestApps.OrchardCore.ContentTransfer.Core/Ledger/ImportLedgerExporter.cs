using System.Globalization;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ContentTransfer.Ledger;

/// <summary>
/// Writes the rows of a run with the writers of Content Transfer's file formats.
/// </summary>
public sealed class ImportLedgerExporter : IImportLedgerExporter
{
    private readonly IImportLedger _ledger;
    private readonly IContentTransferFileFormatProvider[] _formats;
    private readonly IImportLedgerText[] _texts;
    private readonly ILocalClock _localClock;
    private readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ImportLedgerExporter"/> class.
    /// </summary>
    /// <param name="ledger">The ledger.</param>
    /// <param name="formats">The file formats.</param>
    /// <param name="texts">The texts of the importers.</param>
    /// <param name="localClock">The clock of the reader's time zone.</param>
    /// <param name="stringLocalizer">The localizer.</param>
    public ImportLedgerExporter(
        IImportLedger ledger,
        IEnumerable<IContentTransferFileFormatProvider> formats,
        IEnumerable<IImportLedgerText> texts,
        ILocalClock localClock,
        IStringLocalizer<ImportLedgerExporter> stringLocalizer)
    {
        _ledger = ledger;
        _formats = [.. formats.Where(format => format.CanExport)];
        _texts = [.. texts];
        _localClock = localClock;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public IReadOnlyList<string> Extensions
        => [.. _formats.Select(format => format.FileExtension).Distinct(StringComparer.OrdinalIgnoreCase)];

    /// <inheritdoc/>
    public async Task<long> WriteAsync(ImportRun run, ImportLedgerQuery query, string extension, Stream stream, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(stream);

        var format = Array.Find(_formats, candidate => string.Equals(candidate.FileExtension, extension, StringComparison.OrdinalIgnoreCase))
            ?? throw new ArgumentException($"No file format writes '{extension}' files.", nameof(extension));
        var text = Array.Find(_texts, candidate => string.Equals(candidate.Importer, run.Importer, StringComparison.Ordinal));
        var written = 0L;

        using var writer = format.CreateWriter(stream, S["Import ledger"]);

        writer.WriteHeader(
        [
            S["Kind"],
            S["Source kind"],
            S["Source ID"],
            S["Title"],
            S["Belongs to"],
            S["Belongs to ID"],
            S["Outcome"],
            S["Reason"],
            S["Record kind here"],
            S["Record ID here"],
            S["Last looked at"],
        ]);

        await foreach (var entry in _ledger.ReadAsync(query, cancellationToken))
        {
            writer.WriteRow(
            [
                text?.DescribeKind(entry.SourceKind)?.Value ?? entry.SourceKind,
                entry.SourceKind,
                entry.SourceId,
                entry.Label ?? string.Empty,
                entry.GroupId is { } group && run.Groups.TryGetValue(group, out var title) ? title : string.Empty,
                entry.GroupId ?? string.Empty,
                ImportOutcomeText.Describe(entry.Outcome, S),
                entry.Reason is null ? string.Empty : text?.DescribeReason(entry.Reason)?.Value ?? entry.Reason.Code,
                entry.Target.Kind ?? string.Empty,
                entry.Target.Id ?? string.Empty,
                (await _localClock.ConvertToLocalAsync(DateTime.SpecifyKind(entry.ModifiedUtc, DateTimeKind.Utc))).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
            ]);

            written++;
        }

        writer.Flush();

        return written;
    }
}
