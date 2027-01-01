using CrestApps.Core.AI.Mcp;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.Core.Support;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.FileProviders;
using CrestApps.OrchardCore.AI.Mcp.Services;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Protocol;

namespace CrestApps.OrchardCore.AI.Mcp.Handlers;

/// <summary>
/// Handles file resources by reading content from an <see cref="IFileProvider"/> resolved by name.
/// Supported variables:
///   {providerName} - the file provider name to resolve.
///   {fileName} - the file path within the provider.
/// </summary>
public sealed class FileResourceTypeHandler : McpResourceTypeHandlerBase
{
    public const string TypeName = "file";

    private static readonly FileExtensionContentTypeProvider _contentTypeProvider = new();
    private readonly IMcpFileProviderResolver _fileProviderResolver;
    private readonly McpFileResourceOptions _options;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="FileResourceTypeHandler"/> class.
    /// </summary>
    /// <param name="fileProviderResolver">The file provider resolver.</param>
    /// <param name="logger">The logger.</param>
    public FileResourceTypeHandler(
        IMcpFileProviderResolver fileProviderResolver,
        IOptions<McpFileResourceOptions> options,
        ILogger<FileResourceTypeHandler> logger)
    : base(TypeName)
    {
        _fileProviderResolver = fileProviderResolver;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task<ReadResourceResult> GetResultAsync(McpResource resource, IReadOnlyDictionary<string, string> variables, CancellationToken cancellationToken)
    {
        variables.TryGetValue("providerName", out var providerName);
        variables.TryGetValue("fileName", out var fileName);

        if (string.IsNullOrEmpty(fileName))
        {
            return CreateErrorResult(resource.Resource.Uri, "File name is required. Include {fileName} in the URI pattern.");
        }

        var fileProvider = _fileProviderResolver.Resolve(providerName);

        if (fileProvider is null)
        {
            return CreateErrorResult(resource.Resource.Uri, $"File provider not found: '{providerName}'.");
        }

        var fileInfo = fileProvider.GetFileInfo(fileName);

        if (fileInfo is null || !fileInfo.Exists)
        {
            if (_logger.IsEnabled(LogLevel.Debug))
            {
                _logger.LogDebug("File not found for resource URI: {ResourceUri}, provider: {ProviderName}, file: {FileName}", resource.Resource?.Uri.SanitizeLogValue(), providerName.SanitizeLogValue(), fileName.SanitizeLogValue());
            }

            return CreateErrorResult(resource.Resource.Uri, $"File not found: {fileName}");
        }

        if (fileInfo.IsDirectory)
        {
            return CreateErrorResult(resource.Resource.Uri, $"The path '{fileName}' is a directory, not a file. Only file resources are supported.");
        }

        // A file is read into memory to answer, so one larger than the limit is refused rather than read.
        if (fileInfo.Length > _options.MaxBytes)
        {
            return CreateErrorResult(resource.Resource.Uri, $"The file '{fileName}' is too large to read as a resource.");
        }

        if (_logger.IsEnabled(LogLevel.Debug))
        {
            _logger.LogDebug("Reading file resource from provider '{ProviderName}': {FileName}", providerName.SanitizeLogValue(), fileName.SanitizeLogValue());
        }

        // Determine MIME type.
        var mimeType = resource.Resource?.MimeType;

        if (string.IsNullOrEmpty(mimeType))
        {
            if (!_contentTypeProvider.TryGetContentType(fileName, out mimeType))
            {
                mimeType = "application/octet-stream";
            }
        }

        using var stream = fileInfo.CreateReadStream();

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

        using var memoryStream = new MemoryStream();
        await stream.CopyToAsync(memoryStream, cancellationToken);

        return new ReadResourceResult
        {
            Contents =
            [
                new BlobResourceContents
                {
                    Uri = resource.Resource.Uri,
                    MimeType = mimeType,
                    Blob = memoryStream.ToArray(),
                }
            ]
        };
    }
}
