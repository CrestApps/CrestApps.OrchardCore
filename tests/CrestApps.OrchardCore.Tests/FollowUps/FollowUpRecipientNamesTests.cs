using CrestApps.OrchardCore.FollowUps.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using Microsoft.AspNetCore.Identity;
using Moq;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Tests.FollowUps;

public sealed class FollowUpRecipientNamesTests
{
    [Fact]
    public async Task GetAsync_WhenTheDirectoryNamesTheRecipient_ShouldUseThatName()
    {
        // Arrange
        var recipient = new PartyRef(PartyKinds.User, "u1");
        var names = Create(recipient, "Dana Lee (dana@example.com)", new User { UserId = "u1", UserName = "dana" });

        // Act
        var name = await names.GetAsync(recipient, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("Dana Lee (dana@example.com)", name);
    }

    [Fact]
    public async Task GetAsync_WhenNoSourceNamesUsers_ShouldUseTheUserName()
    {
        // Arrange
        var recipient = new PartyRef(PartyKinds.User, "u1");
        var names = Create(recipient, null, new User { UserId = "u1", UserName = "dana" });

        // Act
        var name = await names.GetAsync(recipient, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("dana", name);
    }

    [Theory]
    [InlineData(PartyKinds.User)]
    [InlineData(PartyKinds.Contact)]
    public async Task GetAsync_WhenNothingNamesTheRecipient_ShouldUseItsReference(string kind)
    {
        // Arrange: a user that is gone, and a kind whose feature is off.
        var recipient = new PartyRef(kind, "gone");
        var names = Create(recipient, null, new User { UserId = "u1", UserName = "dana" });

        // Act
        var name = await names.GetAsync(recipient, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal($"{kind}:gone", name);
    }

    [Fact]
    public async Task GetAsync_WithoutARecipient_ShouldReturnNull()
    {
        // Arrange
        var names = Create(default, null, new User { UserId = "u1", UserName = "dana" });

        // Act
        var name = await names.GetAsync(default, TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(name);
    }

    private static FollowUpRecipientNames Create(PartyRef recipient, string directoryName, User user)
    {
        var parties = new Mock<IPartyDirectory>();
        parties.Setup(directory => directory.GetNameAsync(recipient, It.IsAny<CancellationToken>())).ReturnsAsync(directoryName);
        var users = new Mock<UserManager<IUser>>(Mock.Of<IUserStore<IUser>>(), null, null, null, null, null, null, null, null);
        users.Setup(manager => manager.FindByIdAsync(user.UserId)).ReturnsAsync(user);

        return new(parties.Object, new FollowUpUserNames([users.Object], []));
    }
}
