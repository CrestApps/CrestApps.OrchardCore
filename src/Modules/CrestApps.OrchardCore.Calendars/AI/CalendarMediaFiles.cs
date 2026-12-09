using System.Security.Claims;
using CrestApps.OrchardCore.Calendars.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.FileStorage;
using OrchardCore.Media;

namespace CrestApps.OrchardCore.Calendars.AI;

/// <summary>
/// Finds an .ics file in the media library that the person using the AI may use, for <c>importCalendarEvents</c>.
/// </summary>
internal static class CalendarMediaFiles
{
    private const string PublicPrefix = "media/";

    /// <summary>
    /// Reads the text of an .ics file in the media library, as the Media Library lets the person use it.
    /// </summary>
    /// <param name="services">The request's services.</param>
    /// <param name="user">The person using the AI.</param>
    /// <param name="mediaPath">The path from the root of the media library.</param>
    /// <returns>The file's path and text, or why it can't be read.</returns>
    public static async Task<(string Path, string Text, string Error)> ReadIcsAsync(IServiceProvider services, ClaimsPrincipal user, string mediaPath)
    {
        var store = services.GetService<IMediaFileStore>();

        if (store is null)
        {
            return (null, null, "the media library is not available on this site. Import the file on the calendar's Import page instead.");
        }

        if (string.IsNullOrWhiteSpace(mediaPath) || !TryNormalizePath(store, mediaPath, out var path))
        {
            return (null, null, $"'{mediaPath}' is not a media path. Give the path from the root of the media library, for example calendars/holidays.ics, without a drive or a '..' segment, and not URL-encoded.");
        }

        var file = await store.GetFileInfoAsync(path);

        // A path copied from a file's public address starts with the media library's address prefix.
        if ((file is null || file.IsDirectory) && path.StartsWith(PublicPrefix, StringComparison.OrdinalIgnoreCase))
        {
            var withoutPrefix = path.Substring(PublicPrefix.Length);
            var candidate = await store.GetFileInfoAsync(withoutPrefix);

            if (candidate is not null && !candidate.IsDirectory)
            {
                path = withoutPrefix;
                file = candidate;
            }
        }

        if (file is null || file.IsDirectory)
        {
            return (null, null, $"there is no media file at '{path}'.");
        }

        // The Media Library checks the folder permission with the path as the resource.
        var authorizationService = services.GetRequiredService<IAuthorizationService>();

        if (!await authorizationService.AuthorizeAsync(user, MediaPermissions.ManageMedia) ||
            !await authorizationService.AuthorizeAsync(user, MediaPermissions.ManageMediaFolder, (object)path))
        {
            return (null, null, $"the user isn't allowed to use the media file '{path}'.");
        }

        if (!string.Equals(Path.GetExtension(file.Name), ".ics", StringComparison.OrdinalIgnoreCase))
        {
            return (null, null, $"'{path}' is not an .ics file.");
        }

        if (file.Length <= 0)
        {
            return (null, null, $"the media file '{path}' is empty.");
        }

        if (file.Length > CalendarFileImport.MaxBytes)
        {
            return (null, null, $"the media file '{path}' is larger than 10 MB.");
        }

        await using var stream = await store.GetFileStreamAsync(path);
        using var reader = new StreamReader(stream, System.Text.Encoding.UTF8);

        return (path, await reader.ReadToEndAsync(), null);
    }

    private static bool TryNormalizePath(IMediaFileStore store, string value, out string path)
    {
        path = store.NormalizePath(value.Trim().Replace('\\', '/').Trim('/')) ?? string.Empty;

        // A path the permission check could read as another folder than the store does is refused: a drive or scheme,
        // a '.' or '..' segment, an empty segment and URL-encoded or control characters.
        return path.Length > 0 &&
            !path.Contains(':', StringComparison.Ordinal) &&
            !path.Contains('%', StringComparison.Ordinal) &&
            !path.Any(char.IsControl) &&
            path.Split('/').All(segment => !string.IsNullOrWhiteSpace(segment) && segment is not "." and not ".." && !segment.EndsWith('.') && !segment.EndsWith(' '));
    }
}
