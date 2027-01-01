using CrestApps.OrchardCore.Attachments.Models;
using CrestApps.OrchardCore.Users.Models;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.Options;
using OrchardCore.Entities;
using OrchardCore.Media;
using OrchardCore.Media.Fields;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Users.Services;

/// <summary>
/// Keeps the pictures of users that code sets in a folder of the media library.
/// </summary>
internal sealed class UserAvatarWriter : IUserAvatarWriter
{
    /// <summary>
    /// The folder in the media library.
    /// </summary>
    internal const string Folder = "user-avatars";

    private const int SignatureLength = 12;

    private readonly IMediaFileStore _mediaFileStore;
    private readonly IContentTypeProvider _contentTypeProvider;
    private readonly MediaOptions _mediaOptions;

    /// <summary>
    /// Initializes a new instance of the <see cref="UserAvatarWriter"/> class.
    /// </summary>
    /// <param name="mediaFileStore">The media library.</param>
    /// <param name="contentTypeProvider">The content types of file extensions.</param>
    /// <param name="mediaOptions">What the media library allows.</param>
    public UserAvatarWriter(
        IMediaFileStore mediaFileStore,
        IContentTypeProvider contentTypeProvider,
        IOptions<MediaOptions> mediaOptions)
    {
        _mediaFileStore = mediaFileStore;
        _contentTypeProvider = contentTypeProvider;
        _mediaOptions = mediaOptions.Value;
    }

    /// <inheritdoc />
    public async Task<bool> SetAvatarAsync(IUser user, Stream content, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);

        if (user is not User { UserId: { Length: > 0 } userId } found)
        {
            return false;
        }

        using var picture = new MemoryStream();

        await content.CopyToAsync(picture, cancellationToken);

        // What the file is shows in its first bytes. Its name says nothing that can be trusted.
        var start = picture.GetBuffer().AsSpan(0, (int)Math.Min(SignatureLength, picture.Length));
        string extension = null;

        foreach (var format in FileFormats.Images)
        {
            if (format.MatchesSignature(start))
            {
                extension = format.Extensions[0];

                break;
            }
        }

        if (extension is null || (_mediaOptions.MaxFileSize > 0 && picture.Length > _mediaOptions.MaxFileSize) || !UserAvatarRules.IsAllowedExtension(extension, UserAvatarRules.GetAllowedExtensions(_mediaOptions, _contentTypeProvider)))
        {
            return false;
        }

        picture.Position = 0;

        var path = Folder + "/" + userId + extension;

        await _mediaFileStore.CreateFileFromStreamAsync(path, picture, overwrite: true);

        var part = found.GetOrCreate<UserAvatarPart>();

        part.Avatar ??= new MediaField();
        part.Avatar.Paths = [path];
        part.Avatar.MediaTexts = [];
        found.Put(part);

        return true;
    }
}
