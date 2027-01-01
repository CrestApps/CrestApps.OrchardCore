using CrestApps.Core.AI.Mcp;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.Core.Support;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Protocol;
using OrchardCore.Media;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Mcp.Handlers;

/// <summary>
/// Handles media resources by reading content from Orchard Core's media store.
/// Supported variable: {path} - the media path to read.
/// A file the caller may not view is answered as one that does not exist.
/// </summary>
public sealed class MediaResourceTypeHandler : McpResourceTypeHandlerBase
{
    public const string TypeName = "media";

    private static readonly FileExtensionContentTypeProvider _contentTypeProvider = new();

    private readonly IMediaFileStore _mediaFileStore;
    private readonly IAuthorizationService _authorizationService;
    private readonly IPermissionService _permissionService;
    private readonly IServiceProvider _services;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="MediaResourceTypeHandler"/> class.
    /// </summary>
    /// <param name="mediaFileStore">The media file store.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="permissionService">The permission service.</param>
    /// <param name="services">The services of the request, which know who is calling.</param>
    /// <param name="logger">The logger.</param>
    public MediaResourceTypeHandler(
        IMediaFileStore mediaFileStore,
        IAuthorizationService authorizationService,
        IPermissionService permissionService,
        IServiceProvider services,
        ILogger<MediaResourceTypeHandler> logger)
    : base(TypeName)
    {
        _mediaFileStore = mediaFileStore;
        _authorizationService = authorizationService;
        _permissionService = permissionService;
        _services = services;
        _logger = logger;
    }

    protected override async Task<ReadResourceResult> GetResultAsync(McpResource resource, IReadOnlyDictionary<string, string> variables, CancellationToken cancellationToken)
    {
        variables.TryGetValue("path", out var mediaPath);

        if (string.IsNullOrEmpty(mediaPath))
        {
            return CreateErrorResult(resource.Resource.Uri, $"Media URI '{resource.Resource.Uri}' does not contain a valid path.");
        }

        if (_logger.IsEnabled(LogLevel.Debug))
        {
            _logger.LogDebug("Reading media resource from: {MediaPath}", mediaPath.SanitizeLogValue());
        }

        // The file is read by the path that was checked, so both must mean the same file.
        if (!TryGetFilePath(mediaPath, out var filePath) ||
            !await McpResourceCaller.MayReadMediaAsync(_authorizationService, _permissionService, McpResourceCaller.Get(_services), filePath) ||
            await _mediaFileStore.GetFileInfoAsync(filePath) is not { } fileInfo)
        {
            return CreateErrorResult(resource.Resource.Uri, $"Media file not found: {mediaPath}");
        }

        // Determine MIME type.
        var mimeType = resource.Resource?.MimeType;

        if (string.IsNullOrEmpty(mimeType))
        {
            if (!_contentTypeProvider.TryGetContentType(filePath, out mimeType))
            {
                mimeType = "application/octet-stream";
            }
        }

        // Read file content from the media store.
        using var stream = await _mediaFileStore.GetFileStreamAsync(filePath);

        if (IsTextMimeType(mimeType))
        {
            using var reader = new StreamReader(stream);
            var content = await reader.ReadToEndAsync(cancellationToken);

            return new ReadResourceResult
            {
                Contents =
                [
                    new TextResourceContents
                    {
                        Uri = resource.Resource.Uri,
                        MimeType = mimeType,
                        Text = content,
                    }

                ]
            };
        }

        var bytes = new byte[fileInfo.Length];
        await stream.ReadExactlyAsync(bytes, cancellationToken);

        return new ReadResourceResult
        {
            Contents =
            [
                new BlobResourceContents
                {
                    Uri = resource.Resource.Uri,
                    MimeType = mimeType,
                    Blob = bytes,
                }

            ]
        };
    }

    // A path that leaves its folder ("..") or that Windows reads as another name (a colon, a dot or a space at the end of a
    // segment) could be checked as one file and read as another.
    private static bool TryGetFilePath(string mediaPath, out string path)
    {
        path = mediaPath.Replace('\\', '/').Trim('/');

        return path.Length > 0 &&
            !path.Contains(':') &&
            !path.Contains('\0') &&
            path.Split('/').All(segment => segment.Length > 0 && segment[^1] is not ('.' or ' '));
    }
}
