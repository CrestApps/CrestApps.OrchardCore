using OrchardCore.Users;

namespace CrestApps.OrchardCore.Users;

/// <summary>
/// Gives a user a picture, for code that brings people from elsewhere. The User Avatars feature provides one.
/// </summary>
public interface IUserAvatarWriter
{
    /// <summary>
    /// Saves a picture in the media library and sets it on the user. The caller saves the user.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="content">The picture: a JPEG, PNG, GIF or WebP file.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns><see langword="true"/> when the user has the picture; <see langword="false"/> when the file is no picture, or none the site allows.</returns>
    Task<bool> SetAvatarAsync(IUser user, Stream content, CancellationToken cancellationToken = default);
}
