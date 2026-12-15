using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.Users;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Users;
using OrchardCore.Users.Models;
using OrchardCore.Users.Services;

namespace CrestApps.OrchardCore.Tests.Subscriptions;

/// <summary>
/// Pins how the agreement page names its owner, moved into <see cref="SubscriptionOwnerNames"/>: the display name when a
/// provider is registered, otherwise the user name, and nothing for a missing owner or user.
/// </summary>
public sealed class SubscriptionOwnerNamesTests
{
    /// <summary>
    /// With a display name provider, the owner shows by the name it gives.
    /// </summary>
    [Fact]
    public async Task ResolveAsync_WithADisplayNameProvider_UsesTheDisplayName()
    {
        // Arrange
        var displayNames = new Mock<IDisplayNameProvider>();
        displayNames.Setup(provider => provider.GetAsync(It.IsAny<IUser>(), It.IsAny<CancellationToken>())).ReturnsAsync("Ada Lovelace");
        await using var services = Services(displayNames.Object);

        // Act
        var name = await SubscriptionOwnerNames.ResolveAsync(services, "user-1");

        // Assert
        Assert.Equal("Ada Lovelace", name);
    }

    /// <summary>
    /// Without a display name provider, the owner shows by their user name.
    /// </summary>
    [Fact]
    public async Task ResolveAsync_WithoutAProvider_UsesTheUserName()
    {
        // Arrange
        await using var services = Services();

        // Act
        var name = await SubscriptionOwnerNames.ResolveAsync(services, "user-1");

        // Assert
        Assert.Equal("ada", name);
    }

    /// <summary>
    /// An agreement without an owner, or whose owner no longer exists, shows no name.
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("gone")]
    public async Task ResolveAsync_NoOwnerOrNoUser_GivesNoName(string ownerId)
    {
        // Arrange
        await using var services = Services();

        // Act
        var name = await SubscriptionOwnerNames.ResolveAsync(services, ownerId);

        // Assert
        Assert.Null(name);
    }

    private static ServiceProvider Services(IDisplayNameProvider displayNames = null)
    {
        var users = new Mock<IUserService>();
        users.Setup(service => service.GetUserByUniqueIdAsync("user-1")).ReturnsAsync(new User { UserId = "user-1", UserName = "ada" });

        var services = new ServiceCollection().AddSingleton(users.Object);

        if (displayNames is not null)
        {
            services.AddSingleton(displayNames);
        }

        return services.BuildServiceProvider();
    }
}
