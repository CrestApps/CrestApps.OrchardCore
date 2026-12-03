using CrestApps.OrchardCore.Users.Services;
using Microsoft.AspNetCore.StaticFiles;
using OrchardCore.Media;

namespace CrestApps.OrchardCore.Tests.Modules.Users;

/// <summary>
/// The avatar section of the user editor checks the picked media through <see cref="UserAvatarRules"/>. These tests pin
/// what the editor did before the rules moved there: an avatar may have the media library's image extensions only, and
/// with no allowed extensions any file passes.
/// </summary>
public sealed class UserAvatarRulesTests
{
    /// <summary>
    /// Of the media library's extensions, only those of images may be an avatar.
    /// </summary>
    [Fact]
    public void GetAllowedExtensions_KeepsTheMediaLibrarysImageExtensions()
    {
        // Arrange
        var options = new MediaOptions { AllowedFileExtensions = new HashSet<string>([".jpg", ".png", ".pdf", ".mp4"], StringComparer.OrdinalIgnoreCase) };

        // Act
        var extensions = UserAvatarRules.GetAllowedExtensions(options, new FileExtensionContentTypeProvider());

        // Assert
        Assert.Equal([".jpg", ".png"], extensions.Order(StringComparer.Ordinal));
    }

    /// <summary>
    /// A path with an allowed extension passes, and one with another extension is refused.
    /// </summary>
    [Theory]
    [InlineData("avatars/jane.png", true)]
    [InlineData("avatars/jane.jpg", true)]
    [InlineData("avatars/jane.pdf", false)]
    [InlineData("avatars/jane", false)]
    public void IsAllowedExtension_ChecksThePathsExtension(string path, bool expected)
    {
        // Act
        var allowed = UserAvatarRules.IsAllowedExtension(path, [".png", ".jpg"]);

        // Assert
        Assert.Equal(expected, allowed);
    }

    /// <summary>
    /// With no allowed extensions, as on main where the check was skipped, any path passes.
    /// </summary>
    [Fact]
    public void IsAllowedExtension_WithNoAllowedExtensions_AllowsAnyPath()
    {
        // Act and Assert
        Assert.True(UserAvatarRules.IsAllowedExtension("avatars/jane.pdf", []));
        Assert.True(UserAvatarRules.IsAllowedExtension("avatars/jane.pdf", null));
    }
}
