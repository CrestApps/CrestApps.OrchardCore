using System.Text.Json.Nodes;
using CrestApps.Core.AI.Extensions;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.FileStorage;
using OrchardCore.Media;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Agent.Media.Access;

/// <summary>
/// Checks what the Media Library checks on every file and folder a call names: the permission to manage that path.
/// Orchard Core maps the path to the permission for normal folders, the attached media folder, the caller's own folder
/// or the folders of other users, and to the view permission of the folder with Secure Media. A file that gets an
/// extension the site restricts also needs the permission to upload restricted media.
/// </summary>
internal sealed class ManageMediaPathPolicy : AIToolPermissionPolicy
{
    private readonly IMediaFileStore _mediaFileStore;
    private readonly IOptions<MediaOptions> _mediaOptions;

    /// <summary>
    /// Initializes a new instance of the <see cref="ManageMediaPathPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="mediaFileStore">The media store.</param>
    /// <param name="mediaOptions">The media options.</param>
    public ManageMediaPathPolicy(
        IAuthorizationService authorizationService,
        IMediaFileStore mediaFileStore,
        IOptions<MediaOptions> mediaOptions)
        : base(authorizationService)
    {
        _mediaFileStore = mediaFileStore;
        _mediaOptions = mediaOptions;
    }

    /// <inheritdoc/>
    public override Permission Permission => MediaPermissions.ManageMedia;

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (!await AuthorizationService.AuthorizeAsync(context.User, Permission))
        {
            return AIToolAccessDecision.Refuse();
        }

        var newFiles = new List<string>();
        var paths = GetPaths(context, newFiles);

        var isList = context.ToolName == ListMediaFilesTool.TheName && paths.Count == 1;
        var isRecursive = isList && context.Arguments.GetFirstValueOrDefault("recursive", false);

        // A recursive list reads every folder below the one it starts in, and each folder can have its own permission.
        if (isRecursive)
        {
            await foreach (var entry in _mediaFileStore.GetDirectoryContentAsync(paths[0], includeSubDirectories: true))
            {
                if (entry.IsDirectory)
                {
                    paths.Add(entry.Path);
                }
            }
        }

        foreach (var path in paths)
        {
            // The path is the resource. It must be passed as an object: a text would name an authorization policy.
            if (!await AuthorizationService.AuthorizeAsync(context.User, MediaPermissions.ManageMediaFolder, (object)path))
            {
                return AIToolAccessDecision.Refuse($"The current user may not manage '{path}' in the media library.");
            }
        }

        if (newFiles.Any(IsRestricted) && !await AuthorizationService.AuthorizeAsync(context.User, MediaPermissions.UploadRestrictedMedia))
        {
            return AIToolAccessDecision.Refuse("The current user may not store a file with this extension in the media library.");
        }

        if (!isList)
        {
            return AIToolAccessDecision.Allow();
        }

        // Every folder of a recursive list was checked above.
        return AIToolAccessDecision.Allow(new ManageableMediaFolders(isRecursive
            ? paths.ToHashSet(StringComparer.Ordinal)
            : await FindManageableFoldersAsync(context, paths[0])));
    }

    // As the Media Library: a sub-folder the caller may not manage is left out, and its name is not shown.
    private async Task<HashSet<string>> FindManageableFoldersAsync(AIToolAccessContext context, string path)
    {
        var folders = new HashSet<string>(StringComparer.Ordinal);

        await foreach (var entry in _mediaFileStore.GetDirectoryContentAsync(path))
        {
            if (entry.IsDirectory && await AuthorizationService.AuthorizeAsync(context.User, MediaPermissions.ManageMediaFolder, (object)entry.Path))
            {
                folders.Add(entry.Path);
            }
        }

        return folders;
    }

    private bool IsRestricted(string fileName)
    {
        return _mediaOptions.Value.RestrictedFileExtensions?.Contains(Path.GetExtension(fileName)) == true;
    }

    // The paths in the form of the store, read as the tools read them. A tool refuses a path that cannot be put in that
    // form before it does anything, so such a path is left out here.
    private List<string> GetPaths(AIToolAccessContext context, List<string> newFiles)
    {
        var paths = new List<string>();

        switch (context.ToolName)
        {
            case ListMediaFilesTool.TheName:
                AddFolder(GetText(context, "path"));
                break;

            case GetMediaFileTool.TheName:
                AddFile(GetText(context, "path"));
                break;

            case ImportMediaFromUrlTool.TheName:
                AddFolder(GetText(context, "folder"));

                // The name the tool stores the file under, worked out as the tool does.
                var fileName = GetText(context, "fileName")
                    ?? (Uri.TryCreate(GetText(context, "url"), UriKind.Absolute, out var url) ? Uri.UnescapeDataString(url.AbsolutePath) : string.Empty);
                fileName = Path.GetFileName(_mediaFileStore.NormalizePath(fileName)) ?? string.Empty;
                newFiles.Add(context.Services.GetService<IMediaNameNormalizerService>()?.NormalizeFileName(fileName) ?? fileName);
                break;

            case DeleteMediaTool.TheName:
                if (context.Arguments.TryGetFirst<string[]>("paths", out var given) && given is not null)
                {
                    foreach (var path in given)
                    {
                        AddFile(path);
                    }
                }

                break;

            case MoveMediaFilesTool.TheName:
                if (AgentToolArguments.TryReadJsonArray(context.Arguments, "files", out var files) && files is not null)
                {
                    foreach (var file in files)
                    {
                        AddFile(GetText(file, "path"));

                        // The new path in the form the tool stores it in.
                        if (MediaToolSupport.TryNormalizeFilePath(_mediaFileStore, GetText(file, "newPath"), out var newPath))
                        {
                            paths.Add(newPath);
                            newFiles.Add(newPath);
                        }
                    }
                }

                break;

            default:
                throw new NotSupportedException($"The policy does not know which paths the tool '{context.ToolName}' uses.");
        }

        return paths;

        void AddFolder(string path)
        {
            if (MediaToolSupport.TryNormalizeFolderPath(_mediaFileStore, path, out var normalized))
            {
                paths.Add(normalized);
            }
        }

        void AddFile(string path)
        {
            if (MediaToolSupport.TryNormalizeFilePath(_mediaFileStore, path, out var normalized))
            {
                paths.Add(normalized);
            }
        }
    }

    private static string GetText(AIToolAccessContext context, string argument)
    {
        return context.Arguments.TryGetFirstString(argument, out var text)
            ? text
            : null;
    }

    private static string GetText(JsonNode node, string name)
    {
        return node is JsonObject entry && entry[name] is JsonValue value && value.TryGetValue<string>(out var text)
            ? text
            : null;
    }
}
