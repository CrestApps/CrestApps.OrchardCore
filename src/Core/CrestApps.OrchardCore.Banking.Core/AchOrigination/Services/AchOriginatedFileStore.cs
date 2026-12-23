using System.Globalization;
using CrestApps.OrchardCore.Ach;
using CrestApps.OrchardCore.Banking.AchOrigination.Core.Indexes;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.SourceAccess;
using CrestApps.OrchardCore.YesSql.Core.Services;
using CrestApps.OrchardCore.YesSql.Core.SourceAccess;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Core.Services;

/// <summary>
/// Stores the register of bank files in YesSql. A file changed by someone else since it was read is never overwritten.
/// </summary>
public sealed class AchOriginatedFileStore : DocumentCatalog<AchOriginatedFile, AchOriginatedFileIndex>, IAchOriginatedFileStore
{
    /// <summary>
    /// The form days are kept in, which sorts and compares as text.
    /// </summary>
    public const string DateFormat = "yyyy-MM-dd";

    /// <summary>
    /// Initializes a new instance of the <see cref="AchOriginatedFileStore"/> class.
    /// </summary>
    /// <param name="session">The YesSql session.</param>
    public AchOriginatedFileStore(ISession session)
        : base(session)
    {
        CollectionName = AchOriginationConstants.CollectionName;
    }

    /// <inheritdoc />
    protected override bool CheckConcurrency => true;

    /// <inheritdoc />
    public async Task<AchOriginatedFile> ReloadAsync(string id, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);

        if (await FindByIdAsync(id, cancellationToken) is not { } known)
        {
            return null;
        }

        // The session answers with the copy it already has; forgetting it makes the next query read the database.
        Session.Detach(known, CollectionName);

        return await FindByIdAsync(id, cancellationToken);
    }

    /// <inheritdoc />
    public Task<AchOriginatedFile> FindByGroupAsync(string ownerKind, string groupId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(ownerKind);
        ArgumentException.ThrowIfNullOrEmpty(groupId);

        var rejected = nameof(AchFileStatus.Rejected);

        return Session.Query<AchOriginatedFile, AchOriginatedFileIndex>(index => index.OwnerKind == ownerKind && index.GroupId == groupId && index.Status != rejected, collection: CollectionName)
            .FirstOrDefaultAsync(cancellationToken);
    }

    /// <inheritdoc />
    public Task<AchOriginatedFile> FindRejectedByGroupAsync(string ownerKind, string groupId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(ownerKind);
        ArgumentException.ThrowIfNullOrEmpty(groupId);

        var rejected = nameof(AchFileStatus.Rejected);

        return Session.Query<AchOriginatedFile, AchOriginatedFileIndex>(index => index.OwnerKind == ownerKind && index.GroupId == groupId && index.Status == rejected, collection: CollectionName)
            .OrderByDescending(index => index.CreatedUtc)
            .FirstOrDefaultAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<AchOriginatedFile>> ListByDayAsync(string originKey, DateOnly creationDate, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(originKey);

        var date = creationDate.ToString(DateFormat, CultureInfo.InvariantCulture);
        var files = await Session.Query<AchOriginatedFile, AchOriginatedFileIndex>(index => index.OriginKey == originKey && index.CreationDate == date, collection: CollectionName)
            .ListAsync(cancellationToken);

        return files.ToList();
    }

    /// <inheritdoc />
    public async Task<bool> HasContentAsync(string contentHash, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(contentHash);

        return await Session.QueryIndex<AchOriginatedFileIndex>(index => index.ContentHash == contentHash, collection: CollectionName).CountAsync(cancellationToken) > 0;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> ListUnsentIdsAsync(string profileId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(profileId);

        var created = nameof(AchFileStatus.Created);
        var transmitting = nameof(AchFileStatus.Transmitting);

        return (await Session.QueryIndex<AchOriginatedFileIndex>(index => index.ProfileId == profileId && (index.Status == created || index.Status == transmitting), collection: CollectionName).ListAsync(cancellationToken))
            .Select(index => index.ItemId)
            .ToList();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<AchOriginatedFile>> ListWaitingAsync(string ownerKind, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(ownerKind);

        var created = nameof(AchFileStatus.Created);

        return (await Session.Query<AchOriginatedFile, AchOriginatedFileIndex>(index => index.OwnerKind == ownerKind && index.Status == created, collection: CollectionName)
            .OrderBy(index => index.CreatedUtc)
            .ListAsync(cancellationToken)).ToList();
    }

    /// <inheritdoc />
    public async Task<bool> UsesProfileAsync(string profileId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(profileId);

        return await Session.QueryIndex<AchOriginatedFileIndex>(index => index.ProfileId == profileId, collection: CollectionName).CountAsync(cancellationToken) > 0;
    }

    /// <inheritdoc />
    public async Task<(int Count, IReadOnlyList<AchOriginatedFile> Files)> ListPageAsync(AchOriginatedFileQuery query, int skip, int take, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var files = Session.Query<AchOriginatedFile, AchOriginatedFileIndex>(collection: CollectionName);

        if (SourceAccessExpressions.Restrict<AchOriginatedFileIndex>(query.Access ?? SourceAccessFilter.Unrestricted) is { } restrict)
        {
            files = files.Where(restrict);
        }

        if (query.Status is { } status)
        {
            var statusName = status.ToString();
            files = files.Where(index => index.Status == statusName);
        }

        if (!string.IsNullOrEmpty(query.ProfileId))
        {
            var profileId = query.ProfileId;
            files = files.Where(index => index.ProfileId == profileId);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim();

            if (AchTraceNumbers.TryParse(search, out _, out _))
            {
                var ids = (await Session.QueryIndex<AchOriginatedEntryIndex>(index => index.TraceNumber == search, collection: CollectionName).ListAsync(cancellationToken))
                    .Where(entry => entry.FileId is not null)
                    .Select(entry => entry.FileId)
                    .ToArray();

                files = files.Where(index => index.ItemId.IsIn(ids));
            }
            else
            {
                files = files.Where(index => index.FileName.Contains(search));
            }
        }

        var count = await files.CountAsync(cancellationToken);
        var page = await files.OrderByDescending(index => index.CreatedUtc).ThenByDescending(index => index.Id).Skip(skip).Take(take).ListAsync(cancellationToken);

        return (count, page.ToList());
    }
}
