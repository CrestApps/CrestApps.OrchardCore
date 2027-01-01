using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using OrchardCore.Media;

namespace CrestApps.OrchardCore.ThemeDesigner.StarterDesigns;

internal sealed class StarterDesignPictures : IStarterDesignPictures
{
    private readonly IMediaFileStore _fileStore;
    private readonly IAuthorizationService _authorizationService;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public StarterDesignPictures(
        IMediaFileStore fileStore,
        IAuthorizationService authorizationService,
        IHttpContextAccessor httpContextAccessor)
    {
        _fileStore = fileStore;
        _authorizationService = authorizationService;
        _httpContextAccessor = httpContextAccessor;
    }

    /// <inheritdoc />
    public async Task<bool> ExistsAsync(string path, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return await _fileStore.GetFileInfoAsync(path) is not null;
    }

    /// <inheritdoc />
    public async Task<bool> CanChooseAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return _httpContextAccessor.HttpContext?.User is { } user && await _authorizationService.AuthorizeAsync(user, MediaPermissions.ManageMedia);
    }

    /// <summary>
    /// Reads the path out of what a form posts: the field of the media library gives a list of files, and a text field the path.
    /// </summary>
    /// <param name="value">The posted value.</param>
    public static string ReadPath(string value)
    {
        if (value?.TrimStart().StartsWith('[') != true)
        {
            return value;
        }

        try
        {
            return (JsonNode.Parse(value) as JsonArray)?.OfType<JsonObject>().FirstOrDefault()?["path"]?.ToString() ?? string.Empty;
        }
        catch (JsonException)
        {
            return value;
        }
    }
}
