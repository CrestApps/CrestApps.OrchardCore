using System.Security.Claims;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Tests.Agent.Users;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Settings;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Tests.Core.Security;

/// <summary>
/// Work that runs for a user without their request signs in as them only while they may sign in themselves.
/// </summary>
public sealed class UserPrincipalsTests
{
    [Theory]
    [InlineData("user-on", true)]
    [InlineData("user-off", false)]
    [InlineData("gone", false)]
    [InlineData(null, false)]
    public async Task FindEnabledAsync_FindsOnlyUsersWhoMaySignIn(string userId, bool found)
    {
        // Act
        var principal = await Create().FindEnabledAsync(userId);

        // Assert
        Assert.Equal(found ? userId : null, principal?.FindFirstValue(ClaimTypes.NameIdentifier));
    }

    [Fact]
    public async Task FindAsync_FindsADisabledUser()
        => Assert.Equal("user-off", (await Create().FindAsync("user-off")).FindFirstValue(ClaimTypes.NameIdentifier));

    [Fact]
    public async Task FindSuperUserAsync_FindsTheSitesSuperUser()
        => Assert.Equal("user-on", (await Create().FindSuperUserAsync()).FindFirstValue(ClaimTypes.NameIdentifier));

    [Fact]
    public async Task WithoutTheUsersFeature_FindsNobody()
    {
        // Arrange
        var principals = new UserPrincipals(Site());

        // Act and assert
        Assert.Null(await principals.FindEnabledAsync("user-on"));
        Assert.Null(await principals.FindSuperUserAsync());
    }

    private static UserPrincipals Create()
    {
        var store = new FakeUserStore();
        store.Users.Add(new User { UserId = "user-on", UserName = "on", IsEnabled = true });
        store.Users.Add(new User { UserId = "user-off", UserName = "off", IsEnabled = false });

        var users = new UserManager<IUser>(
            store,
            Options.Create(new IdentityOptions()),
            new PasswordHasher<IUser>(),
            [],
            [],
            new UpperInvariantLookupNormalizer(),
            new IdentityErrorDescriber(),
            new ServiceCollection().BuildServiceProvider(),
            NullLogger<UserManager<IUser>>.Instance);
        var factory = new Mock<IUserClaimsPrincipalFactory<IUser>>();
        factory.Setup(value => value.CreateAsync(It.IsAny<IUser>()))
            .ReturnsAsync((IUser user) => new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, ((User)user).UserId)], "Test")));

        return new UserPrincipals(Site(), users, factory.Object);
    }

    private static ISiteService Site()
    {
        var site = new Mock<ISite>();
        site.SetupGet(value => value.SuperUser).Returns("user-on");
        var siteService = new Mock<ISiteService>();
        siteService.Setup(value => value.GetSiteSettingsAsync()).ReturnsAsync(site.Object);

        return siteService.Object;
    }
}
