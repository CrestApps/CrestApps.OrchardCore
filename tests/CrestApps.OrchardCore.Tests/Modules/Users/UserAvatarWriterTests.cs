using CrestApps.OrchardCore.Users.Models;
using CrestApps.OrchardCore.Users.Services;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Entities;
using OrchardCore.Media;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Tests.Modules.Users;

/// <summary>
/// Pictures of users that code sets.
/// </summary>
public sealed class UserAvatarWriterTests
{
    private static readonly byte[] _png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0, 0, 0];

    private readonly Mock<IMediaFileStore> _files = new();

    [Fact]
    public async Task SetAvatarAsync_KeepsThePictureUnderTheUsersIdByWhatTheFileIs()
    {
        // Arrange
        var user = new User { UserId = "u1" };

        // Act
        var isSet = await CreateWriter().SetAvatarAsync(user, new MemoryStream(_png), TestContext.Current.CancellationToken);

        // Assert
        Assert.True(isSet);
        Assert.Equal(["user-avatars/u1.png"], user.GetOrCreate<UserAvatarPart>().Avatar.Paths);
        _files.Verify(store => store.CreateFileFromStreamAsync("user-avatars/u1.png", It.IsAny<Stream>(), true), Times.Once);
    }

    [Theory]
    [InlineData("<svg xmlns='http://www.w3.org/2000/svg' onload='alert(1)'/>", 0)]
    [InlineData("MZ this is a program", 0)]
    [InlineData("", 0)]
    public async Task SetAvatarAsync_RefusesWhatIsNoPicture(string content, int maxFileSize)
        => await AssertRefusedAsync(System.Text.Encoding.UTF8.GetBytes(content), maxFileSize);

    [Fact]
    public async Task SetAvatarAsync_RefusesAPictureLargerThanTheMediaLibraryTakes()
        => await AssertRefusedAsync(_png, maxFileSize: 5);

    private async Task AssertRefusedAsync(byte[] content, int maxFileSize)
    {
        // Arrange
        var user = new User { UserId = "u1" };

        // Act
        var isSet = await CreateWriter(maxFileSize).SetAvatarAsync(user, new MemoryStream(content), TestContext.Current.CancellationToken);

        // Assert
        Assert.False(isSet);
        Assert.Null(user.GetOrCreate<UserAvatarPart>().Avatar?.Paths);
        _files.VerifyNoOtherCalls();
    }

    private UserAvatarWriter CreateWriter(int maxFileSize = 0)
        => new(_files.Object, new FileExtensionContentTypeProvider(), Options.Create(new MediaOptions { MaxFileSize = maxFileSize, AllowedFileExtensions = [".png", ".jpg", ".svg"] }));
}
