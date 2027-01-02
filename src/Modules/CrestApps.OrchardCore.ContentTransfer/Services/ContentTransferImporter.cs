using CrestApps.OrchardCore.ContentTransfer.BackgroundTasks;
using CrestApps.OrchardCore.ContentTransfer.Indexes;
using CrestApps.OrchardCore.ContentTransfer.Models;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.Entities;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.ContentTransfer.Services;

/// <summary>
/// Runs an import through the same steps as the background task, and waits for it.
/// </summary>
internal sealed class ContentTransferImporter : IContentTransferImporter
{
    private readonly IServiceScopeFactory _scopes;
    private readonly IStore _store;
    private readonly IContentDefinitionManager _contentDefinitionManager;
    private readonly IEnumerable<IContentImportRowTypeProvider> _rowTypes;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="ContentTransferImporter"/> class.
    /// </summary>
    /// <param name="scopes">Makes the scope the import runs in.</param>
    /// <param name="store">The store.</param>
    /// <param name="contentDefinitionManager">The content definitions.</param>
    /// <param name="rowTypes">The content types a file may have rows of.</param>
    /// <param name="clock">The clock.</param>
    public ContentTransferImporter(
        IServiceScopeFactory scopes,
        IStore store,
        IContentDefinitionManager contentDefinitionManager,
        IEnumerable<IContentImportRowTypeProvider> rowTypes,
        IClock clock)
    {
        _scopes = scopes;
        _store = store;
        _contentDefinitionManager = contentDefinitionManager;
        _rowTypes = rowTypes;
        _clock = clock;
    }

    /// <inheritdoc />
    public async Task<ContentTransferImportResult> ImportAsync(ContentTransferImportRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.ImportId);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.StoredFileName);

        await AddAsync(request, cancellationToken);

        await using (var scope = _scopes.CreateAsyncScope())
        {
            await ImportFilesBackgroundTask.ProcessEntriesAsync(scope.ServiceProvider, request.ImportId, cancellationToken);
        }

        // The import works in sessions of its own, so its entry is read in one too.
        await using var session = _store.CreateSession();
        var entry = await FindAsync(session, request.ImportId, cancellationToken);

        if (entry is null)
        {
            return new ContentTransferImportResult(ContentTransferEntryStatus.Deleting, null, new Dictionary<int, string>());
        }

        var progress = entry.GetOrCreate<ImportFileProcessStatsPart>();
        var failed = (progress.Errors ?? []).Order().ToDictionary(row => row, row => progress.ErrorMessages?.GetValueOrDefault(row));
        var result = new ContentTransferImportResult(entry.Status, entry.Error, failed);

        if (result.IsCompleted || entry.Status == ContentTransferEntryStatus.Failed)
        {
            session.Delete(entry);
            await session.SaveChangesAsync(cancellationToken);
        }

        return result;
    }

    private static Task<ContentTransferEntry> FindAsync(ISession session, string importId, CancellationToken cancellationToken)
        => session.Query<ContentTransferEntry, ContentTransferEntryIndex>(index => index.EntryId == importId).FirstOrDefaultAsync(cancellationToken);

    private async Task AddAsync(ContentTransferImportRequest request, CancellationToken cancellationToken)
    {
        await using var session = _store.CreateSession();

        if (await FindAsync(session, request.ImportId, cancellationToken) is not null)
        {
            return;
        }

        var entry = new ContentTransferEntry
        {
            EntryId = request.ImportId,
            ContentType = request.ContentType,
            Owner = request.UserId,
            UploadedFileName = Path.GetFileName(request.StoredFileName),
            StoredFileName = request.StoredFileName,
            Status = ContentTransferEntryStatus.Pending,
            Direction = ContentTransferDirection.Import,
            CreatedUtc = _clock.UtcNow,
        };

        entry.Put(new ImportContentOptionsPart { PublishImportedContent = request.Publish, RowContentTypes = await GetRowTypesAsync(request.ContentType) });

        // The background task leaves it to the code that asked for it.
        entry.Put(new DrivenImportPart());
        request.Configure?.Invoke(entry);

        await session.SaveAsync(entry, cancellationToken: cancellationToken);
        await session.SaveChangesAsync(cancellationToken);
    }

    private async Task<string[]> GetRowTypesAsync(string contentType)
    {
        if (await _contentDefinitionManager.GetTypeDefinitionAsync(contentType) is not { } definition)
        {
            return [];
        }

        var types = new List<string>();

        foreach (var type in ContentImportRowTypes.Collect(_rowTypes, definition))
        {
            if (await _contentDefinitionManager.GetTypeDefinitionAsync(type) is not null)
            {
                types.Add(type);
            }
        }

        return types.Count < 2 ? [] : [.. types];
    }
}
