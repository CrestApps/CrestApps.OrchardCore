using CrestApps.OrchardCore.Attachments.Models;
using Microsoft.AspNetCore.Http;
using OrchardCore.Media;

namespace CrestApps.OrchardCore.Theming.Services;

/// <summary>
/// Keeps the uploaded logo in the site's media library. A logo is a JPEG, PNG, GIF or WebP picture, told by its bytes
/// and not by its name, so nothing that could run as a page is served from the site as its logo.
/// </summary>
internal sealed class ThemeLogoStore
{
    /// <summary>
    /// The largest logo, in bytes. It is loaded by every page.
    /// </summary>
    public const long MaxBytes = 1024 * 1024;

    private const string Folder = "site-theme";

    private readonly IMediaFileStore _mediaFileStore;

    public ThemeLogoStore(IMediaFileStore mediaFileStore)
    {
        _mediaFileStore = mediaFileStore;
    }

    /// <summary>
    /// Gets the extensions of the pictures a logo can be, for a file picker.
    /// </summary>
    public static string AcceptedExtensions { get; } = string.Join(',', FileFormats.Images.SelectMany(format => format.Extensions));

    /// <summary>
    /// Gets the public address of a file of the media library.
    /// </summary>
    public string GetUrl(string path)
        => string.IsNullOrWhiteSpace(path) ? null : _mediaFileStore.MapPathToPublicUrl(path);

    /// <summary>
    /// Saves a picture under a new name, so browsers that kept the logo before it load the new one.
    /// </summary>
    /// <returns>The path in the media library, or <see langword="null"/> when the file is not a picture.</returns>
    public async Task<string> SaveAsync(IFormFile file)
    {
        await using var content = new MemoryStream();
        await file.CopyToAsync(content);

        var format = FileFormats.Detect(content.GetBuffer().AsSpan(0, (int)content.Length), file.FileName, file.ContentType, FileFormats.Images);

        if (format is null)
        {
            return null;
        }

        content.Position = 0;

        return await _mediaFileStore.CreateFileFromStreamAsync($"{Folder}/logo-{Guid.NewGuid():N}{format.PreferredExtension}", content);
    }

    /// <summary>
    /// Deletes a logo this store saved. Any other file of the media library, which a recipe can name as the logo, is left
    /// alone.
    /// </summary>
    public Task DeleteAsync(string path)
        => path?.StartsWith($"{Folder}/logo-", StringComparison.Ordinal) == true
            ? _mediaFileStore.TryDeleteFileAsync(path)
            : Task.CompletedTask;
}
