using CrestApps.OrchardCore.BackgroundWork;
using CrestApps.OrchardCore.DncRegistry.RegistryFiles.Indexes;
using CrestApps.OrchardCore.DncRegistry.RegistryFiles.Models;
using CrestApps.OrchardCore.DncRegistry.Services;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.DncRegistry.RegistryFiles.Services;

/// <summary>
/// The default <see cref="IRegistryFileManager"/>. A file is read twice: once to see that all of it can be used, and
/// once to take its numbers in. A full file is built beside the copy in use, which goes on answering until then.
/// </summary>
public sealed class DefaultRegistryFileManager : IRegistryFileManager
{
    /// <summary>
    /// How often a file whose reading stops on an error is tried.
    /// </summary>
    public const int MaximumAttempts = 5;

    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromHours(2);

    private readonly ISession _session;
    private readonly RegistryNumberTable _numbers;
    private readonly ILocalDncFileStore _files;
    private readonly IDistributedLock _distributedLock;
    private readonly BackgroundWorkPacingOptions _pacing;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="DefaultRegistryFileManager"/> class.
    /// </summary>
    /// <param name="session">The YesSql session.</param>
    /// <param name="numbers">The table of the copies' numbers.</param>
    /// <param name="files">The store of the uploaded files.</param>
    /// <param name="distributedLock">The distributed lock.</param>
    /// <param name="pacing">How hard background work may push the database.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="logger">The logger.</param>
    public DefaultRegistryFileManager(
        ISession session,
        RegistryNumberTable numbers,
        ILocalDncFileStore files,
        IDistributedLock distributedLock,
        IOptions<BackgroundWorkPacingOptions> pacing,
        IClock clock,
        ILogger<DefaultRegistryFileManager> logger)
    {
        _session = session;
        _numbers = numbers;
        _files = files;
        _distributedLock = distributedLock;
        _pacing = pacing.Value;
        _clock = clock;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task<RegistryFile> AddAsync(RegistryFile file, Stream content, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(content);

        file.ItemId = IdGenerator.GenerateId();
        file.Country = file.Country.ToUpperInvariant();
        file.Status = RegistryFileStatus.Waiting;
        file.CreatedUtc = _clock.UtcNow;
        file.ModifiedUtc = file.CreatedUtc;
        file.StoredFileName = await _files.CreateFileFromStreamAsync($"registry-{file.ItemId}.txt", content, overwrite: false);

        await _session.SaveAsync(file, collection: DncRegistryConstants.CollectionName, cancellationToken: cancellationToken);

        return file;
    }

    /// <inheritdoc/>
    public async Task<(IReadOnlyList<RegistryFile> Files, int Count)> PageAsync(int skip, int take, CancellationToken cancellationToken = default)
    {
        var count = await _session.QueryIndex<RegistryFileIndex>(collection: DncRegistryConstants.CollectionName).CountAsync(cancellationToken);
        var files = await _session.Query<RegistryFile, RegistryFileIndex>(collection: DncRegistryConstants.CollectionName)
            .OrderByDescending(index => index.CreatedUtc)
            .ThenByDescending(index => index.ItemId)
            .Skip(skip)
            .Take(take)
            .ListAsync(cancellationToken);

        return (files.ToArray(), count);
    }

    /// <inheritdoc/>
    public Task<RegistryCopy> GetCopyAsync(string country, CancellationToken cancellationToken = default)
        => QueryCopy(_session, country).FirstOrDefaultAsync(cancellationToken);

    /// <inheritdoc/>
    public async Task<int> ProcessAsync(CancellationToken cancellationToken = default)
    {
        // One at a time: a file with changes needs the one before it.
        var (locker, locked) = await _distributedLock.TryAcquireLockAsync("dnc-registry-files", _lockTimeout, _lockExpiration);

        if (!locked)
        {
            return 0;
        }

        await using var acquiredLock = locker;

        var waiting = (await _session
            .Query<RegistryFile, RegistryFileIndex>(
                index => index.Status == RegistryFileStatus.Waiting || index.Status == RegistryFileStatus.Loading || index.Status == RegistryFileStatus.Failed,
                collection: DncRegistryConstants.CollectionName)
            .ListAsync(cancellationToken))
            .Where(file => file.FailedAttempts < MaximumAttempts)
            .OrderBy(file => file.DownloadedOn)
            .ThenBy(file => file.Kind)
            .ThenBy(file => file.CreatedUtc)
            .ToArray();
        var count = 0;
        var stopped = new HashSet<string>(StringComparer.Ordinal);

        foreach (var file in waiting)
        {
            // The files after one that stopped build on it, so they wait for it.
            if (stopped.Contains(file.Country))
            {
                continue;
            }

            try
            {
                await ProcessAsync(file, cancellationToken);
                count++;
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                _logger.LogError(exception, "Reading the do-not-call registry file '{FileId}' stopped. It is tried again.", file.ItemId);

                stopped.Add(file.Country);
                await UpdateAsync(
                    file,
                    item =>
                    {
                        item.FailedAttempts++;
                        item.Problem = RegistryFileProblem.Error;
                        item.Status = RegistryFileStatus.Failed;
                    },
                    cancellationToken);
            }
        }

        return count;
    }

    private async Task ProcessAsync(RegistryFile file, CancellationToken cancellationToken)
    {
        var copy = await ReadCopyAsync(file.Country, cancellationToken);
        var isFull = file.Kind == RegistryFileKind.Full;

        if (copy is null && !isFull)
        {
            await RefuseAsync(file, RegistryFileProblem.NoFullFile, null, cancellationToken);

            return;
        }

        if (copy is not null && (isFull ? file.DownloadedOn < copy.DownloadedOn : file.DownloadedOn <= copy.DownloadedOn))
        {
            await RefuseAsync(file, RegistryFileProblem.OutOfOrder, null, cancellationToken);

            return;
        }

        var content = await _files.GetFileInfoAsync(file.StoredFileName);

        if (content is null)
        {
            await RefuseAsync(file, RegistryFileProblem.FileMissing, null, cancellationToken);

            return;
        }

        await UpdateAsync(
            file,
            item =>
            {
                item.Problem = RegistryFileProblem.None;
                item.Status = RegistryFileStatus.Loading;
            },
            cancellationToken);

        var areaCodes = new HashSet<string>(file.AreaCodes, StringComparer.Ordinal);
        var (problem, line) = await CheckAsync(file, areaCodes, cancellationToken);

        if (problem != RegistryFileProblem.None)
        {
            await RefuseAsync(file, problem, line, cancellationToken);

            return;
        }

        var oldCopyNumber = copy?.CopyNumber;
        var copyNumber = isFull ? file.CreatedUtc.Ticks : copy.CopyNumber;

        if (isFull)
        {
            // What an earlier try left behind.
            await DeleteCopyAsync(copyNumber, cancellationToken);
        }

        await LoadAsync(file, copyNumber, cancellationToken);

        await UseCopyAsync(file, copyNumber, areaCodes, cancellationToken);
        await _files.TryDeleteFileAsync(file.StoredFileName);

        if (isFull && oldCopyNumber is not null && oldCopyNumber != copyNumber)
        {
            await DeleteCopyAsync(oldCopyNumber.Value, cancellationToken);
        }

        if (_logger.IsEnabled(LogLevel.Information))
        {
            _logger.LogInformation("Read the do-not-call registry file '{FileId}' with {Records} records.", file.ItemId, file.Records);
        }
    }

    private async Task<(RegistryFileProblem Problem, long? Line)> CheckAsync(RegistryFile file, HashSet<string> areaCodes, CancellationToken cancellationToken)
    {
        var hasOwnCodes = areaCodes.Count > 0;
        file.Records = 0;

        await foreach (var (number, line, record) in ReadAsync(file, cancellationToken))
        {
            if (record is null)
            {
                return (RegistryFileProblem.UnreadableLine, number);
            }

            file.Records++;

            if (!hasOwnCodes)
            {
                areaCodes.Add(record.Value.AreaCode);
            }
        }

        if (file.ExpectedRecords is not null && file.ExpectedRecords != file.Records)
        {
            return (RegistryFileProblem.WrongCount, null);
        }

        // A month without a change gives an empty file, but a registry without a number is a download that failed.
        return file.Records == 0 && file.Kind == RegistryFileKind.Full
            ? (RegistryFileProblem.Empty, null)
            : (RegistryFileProblem.None, null);
    }

    private async Task LoadAsync(RegistryFile file, long copyNumber, CancellationToken cancellationToken)
    {
        var batch = new Dictionary<long, bool>(RegistryNumberTable.BatchSize);

        await foreach (var (_, _, record) in ReadAsync(file, cancellationToken))
        {
            // The last word about a number counts when it came and left within one file.
            batch[_numbers.Hash(record.Value.Number)] = !record.Value.IsRemoved;

            if (batch.Count == RegistryNumberTable.BatchSize)
            {
                await ApplyAsync();
            }
        }

        await ApplyAsync();

        async Task ApplyAsync()
        {
            await BackgroundWorkPacer.RunBatchAsync(
                async token =>
                {
                    await _numbers.ApplyAsync(copyNumber, batch, file.Kind == RegistryFileKind.Full, token);

                    return batch.Count;
                },
                _pacing,
                cancellationToken);
            batch.Clear();
        }
    }

    private async IAsyncEnumerable<(long Number, string Line, RegistryFileLine? Record)> ReadAsync(
        RegistryFile file,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await using var stream = await _files.GetFileStreamAsync(await _files.GetFileInfoAsync(file.StoredFileName));
        using var reader = new StreamReader(stream);
        var number = 0L;

        while (await reader.ReadLineAsync(cancellationToken) is { } line)
        {
            number++;

            if (line.Length == 0 || (number == 1 && RegistryFileReader.IsHeader(line)))
            {
                continue;
            }

            yield return (number, line, RegistryFileReader.TryRead(line, file.Kind, out var record) ? record : null);
        }
    }

    private async Task DeleteCopyAsync(long copyNumber, CancellationToken cancellationToken)
    {
        foreach (var slice in RegistryNumberTable.GetSlices())
        {
            await BackgroundWorkPacer.RunBatchAsync(token => _numbers.DeleteSliceAsync(copyNumber, slice, token), _pacing, cancellationToken);
        }
    }

    private async Task RefuseAsync(RegistryFile file, RegistryFileProblem problem, long? line, CancellationToken cancellationToken)
    {
        await UpdateAsync(
            file,
            item =>
            {
                item.Problem = problem;
                item.ProblemLine = line;
                item.Records = file.Records;
                item.Status = RegistryFileStatus.Refused;
            },
            cancellationToken);

        if (!string.IsNullOrEmpty(file.StoredFileName))
        {
            await _files.TryDeleteFileAsync(file.StoredFileName);
        }
    }

    private async Task<RegistryCopy> ReadCopyAsync(string country, CancellationToken cancellationToken)
    {
        await using var session = _session.Store.CreateSession();

        return await QueryCopy(session, country).FirstOrDefaultAsync(cancellationToken);
    }

    // The copy and the file change together, so that the copy never claims a day it isn't from.
    private async Task UseCopyAsync(RegistryFile file, long copyNumber, HashSet<string> areaCodes, CancellationToken cancellationToken)
    {
        await using var session = _session.Store.CreateSession();

        var copy = await QueryCopy(session, file.Country).FirstOrDefaultAsync(cancellationToken) ?? new RegistryCopy { Country = file.Country };
        copy.CopyNumber = copyNumber;
        copy.DownloadedOn = file.DownloadedOn;

        if (file.Kind == RegistryFileKind.Full)
        {
            copy.AreaCodes = [.. areaCodes.Order(StringComparer.Ordinal)];
        }

        await session.SaveAsync(copy, collection: DncRegistryConstants.CollectionName, cancellationToken: cancellationToken);

        var stored = await QueryFile(session, file.ItemId).FirstOrDefaultAsync(cancellationToken);
        stored.Records = file.Records;
        stored.Status = RegistryFileStatus.Loaded;
        stored.ModifiedUtc = _clock.UtcNow;

        await session.SaveAsync(stored, collection: DncRegistryConstants.CollectionName, cancellationToken: cancellationToken);
        await session.SaveChangesAsync(cancellationToken);
    }

    // Saved at once in a session of its own, so that the page shows where the file is while the rest goes on.
    private async Task UpdateAsync(RegistryFile file, Action<RegistryFile> change, CancellationToken cancellationToken)
    {
        await using var session = _session.Store.CreateSession();

        var stored = await QueryFile(session, file.ItemId).FirstOrDefaultAsync(cancellationToken);

        if (stored is null)
        {
            return;
        }

        change(stored);
        stored.ModifiedUtc = _clock.UtcNow;

        await session.SaveAsync(stored, collection: DncRegistryConstants.CollectionName, cancellationToken: cancellationToken);
        await session.SaveChangesAsync(cancellationToken);
    }

    private static IQuery<RegistryCopy, RegistryCopyIndex> QueryCopy(ISession session, string country)
        => session.Query<RegistryCopy, RegistryCopyIndex>(index => index.Country == country, collection: DncRegistryConstants.CollectionName);

    private static IQuery<RegistryFile, RegistryFileIndex> QueryFile(ISession session, string id)
        => session.Query<RegistryFile, RegistryFileIndex>(index => index.ItemId == id, collection: DncRegistryConstants.CollectionName);
}
