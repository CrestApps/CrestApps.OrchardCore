using System.Security.Cryptography;
using System.Text;
using CrestApps.OrchardCore.ContentTransfer.Models;
using CrestApps.OrchardCore.ContentTransfer.Services;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Moodle.ViewModels;
using CrestApps.OrchardCore.Users.LegacyPasswords;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;

namespace CrestApps.OrchardCore.Learning.Moodle.Services;

/// <summary>
/// Gathers what the pages show of the packages of a move.
/// </summary>
public sealed class MoodlePackagePages
{
    /// <summary>
    /// The form field a file of a package is sent in.
    /// </summary>
    public const string FileFieldName = "file";

    private readonly IMoodlePackageService _packages;
    private readonly MoodleServerPackages _serverPackages;
    private readonly MoodleSourceWorkspaces _workspaces;
    private readonly IContentTransferChunkFileUploadService _uploads;
    private readonly ContentImportOptions _options;
    private readonly MoodleLedgerText _text;
    private readonly ILegacyPasswordService _passwords;

    private readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodlePackagePages"/> class.
    /// </summary>
    /// <param name="packages">The packages.</param>
    /// <param name="serverPackages">The packages in the folder of the server.</param>
    /// <param name="workspaces">The extracted packages.</param>
    /// <param name="uploads">The uploads that are under way.</param>
    /// <param name="options">The limits of an upload.</param>
    /// <param name="text">Says why something was refused.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    /// <param name="passwords">Keeps passwords of other systems, when that feature is on.</param>
    public MoodlePackagePages(
        IMoodlePackageService packages,
        MoodleServerPackages serverPackages,
        MoodleSourceWorkspaces workspaces,
        IContentTransferChunkFileUploadService uploads,
        IOptions<ContentImportOptions> options,
        MoodleLedgerText text,
        IStringLocalizer<MoodlePackagePages> stringLocalizer,
        ILegacyPasswordService passwords = null)
    {
        _packages = packages;
        _serverPackages = serverPackages;
        _workspaces = workspaces;
        _uploads = uploads;
        _options = options.Value;
        _text = text;
        _passwords = passwords;
        S = stringLocalizer;
    }

    /// <summary>
    /// Describes the form that uploads a package.
    /// </summary>
    /// <param name="sourceId">The move, or <see langword="null"/> for a new one.</param>
    /// <param name="package">The package whose files are missing, or <see langword="null"/> for a new one.</param>
    /// <returns>The form.</returns>
    public MoodlePackageUploadViewModel BuildUpload(string sourceId, MoodleSourcePackage package = null)
        => new()
        {
            SourceId = sourceId,
            Package = package,
            MaxFileSize = _options.MaxUploadFileSize,
            MaxChunkSize = _options.MaxUploadChunkSize,
        };

    /// <summary>
    /// Lists the packages on the server that a move doesn't have.
    /// </summary>
    /// <param name="source">The move, or <see langword="null"/> for a new one.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The packages.</returns>
    public async Task<MoodleServerPackagesViewModel> BuildServerPackagesAsync(MoodleSource source, CancellationToken cancellationToken)
        => new()
        {
            SourceId = source?.ItemId,
            Packages =
            [
                .. (await _serverPackages.ListAsync(cancellationToken))
                    .Where(manifest => source is null || (MoodleSourcePackage.GetSiteKey(manifest) == source.SiteKey && source.Packages.All(package => package.Id != manifest.PackageId))),
            ],
        };

    /// <summary>
    /// Adds what the page of a move shows of its packages.
    /// </summary>
    /// <param name="model">The page.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task that completes when it is added.</returns>
    public async Task AddAsync(MoodleMoveViewModel model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);

        var source = model.Source;
        var current = source.GetPackage();

        model.PackageUpload = BuildUpload(source.ItemId);
        model.ServerPackages = await BuildServerPackagesAsync(source, cancellationToken);
        model.Packages = new AdminListContext<MoodlePackageRow>
        {
            Source =
            [
                .. source.Packages
                    .OrderByDescending(package => package.SnapshotUtc)
                    .Select(package => new MoodlePackageRow { SourceId = source.ItemId, Package = package, IsCurrent = package == current, CanRemove = !model.IsInUse }),
            ],
        };

        if (current is not null)
        {
            model.PackageState = await GetStateAsync(source, cancellationToken);
            model.PackageContents = await GetContentsAsync(current, cancellationToken);
            model.CanKeepPasswords = _passwords is not null;
        }
    }

    /// <summary>
    /// Says whether the package a run would read is ready, and has it extracted when it isn't.
    /// </summary>
    /// <param name="source">The move.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The state.</returns>
    public async Task<MoodlePackageStateViewModel> GetStateAsync(MoodleSource source, CancellationToken cancellationToken)
    {
        var (error, detail) = await _workspaces.PrepareAsync(source, cancellationToken);

        return new MoodlePackageStateViewModel
        {
            State = error is null ? MoodlePackageStateViewModel.Ready : error == MoodleSourceErrors.Preparing ? MoodlePackageStateViewModel.Preparing : MoodlePackageStateViewModel.Failed,
            Error = error is null ? null : _text.DescribeBackupError(error, detail).Value,
        };
    }

    /// <summary>
    /// Says of each volume of a package whether it is here, and how much of it has arrived from this person.
    /// </summary>
    /// <param name="source">The move.</param>
    /// <param name="package">The package.</param>
    /// <param name="userId">The person who uploads.</param>
    /// <returns>The volumes, as the script of the page reads them.</returns>
    public IEnumerable<object> DescribeVolumes(MoodleSource source, MoodleSourcePackage package, string userId)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(package);

        return package.Volumes.Select(volume =>
        {
            var isStored = package.IsOnServer || volume.StorageKey is not null;
            var uploadId = GetUploadId(source.ItemId, package.Id, volume.Hash, userId);

            return new
            {
                name = volume.Name,
                size = volume.Size,
                isStored,
                uploadId,
                received = isStored ? 0 : _uploads.GetReceivedLength(uploadId, volume.Name, FileFieldName),
            };
        });
    }

    // The same for every try of one person, so that an upload goes on also in another browser, and another one for each
    // person, so that two who upload the same file don't write into one.
    private static Guid GetUploadId(string sourceId, string packageId, string hash, string userId)
        => new(SHA256.HashData(Encoding.UTF8.GetBytes($"{sourceId}|{packageId}|{hash}|{userId}")).AsSpan(0, 16));

    private string DescribeTable(string table)
        => table switch
        {
            "logstore_standard_log" => S["Entries of the log"],
            "messages" => S["Private messages"],
            "post" => S["Blog posts and notes about people"],
            "competency_userevidence" => S["Evidence of prior learning"],
            _ => _text.DescribeKind(table) ?? S["Rows of the table '{0}'", table],
        };

    private async Task<MoodlePackageContentsViewModel> GetContentsAsync(MoodleSourcePackage package, CancellationToken cancellationToken)
    {
        if (await _packages.ReadManifestAsync(package, cancellationToken) is not { } manifest)
        {
            return null;
        }

        return new MoodlePackageContentsViewModel
        {
            Manifest = manifest,
            People = manifest.Tables.TryGetValue(MoodleTables.Users, out var people) ? people.Rows : 0,
            Records = manifest.Tables.Values.Sum(table => table.Rows),
            CoursesWithoutContent = [.. manifest.Courses.Where(course => course.Size == 0).OrderBy(course => course.FullName, StringComparer.CurrentCultureIgnoreCase)],
            Left =
            [
                .. manifest.Tables
                    .Where(table => table.Value.Counted > table.Value.Rows)
                    .Select(table => KeyValuePair.Create(DescribeTable(table.Key), table.Value.Counted - table.Value.Rows))
                    .OrderByDescending(table => table.Value),
            ],
        };
    }
}
