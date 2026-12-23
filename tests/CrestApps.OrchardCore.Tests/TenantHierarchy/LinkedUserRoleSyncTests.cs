using CrestApps.OrchardCore.TenantHierarchy.Core.Services;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using CrestApps.OrchardCore.TenantHierarchy.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Environment.Shell;
using OrchardCore.Modules;
using OrchardCore.Security;
using OrchardCore.Security.Services;
using OrchardCore.Users;
using OrchardCore.Users.Models;
using YSession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.TenantHierarchy;

/// <summary>
/// A role the parent took from a linked user ends what the user has open with it, such as an AI chat, as the role editor
/// does: both write a new security stamp.
/// </summary>
public sealed class LinkedUserRoleSyncTests
{
    [Theory]
    [InlineData("Editor", 1)]
    [InlineData("Editor,Moderator", 0)]
    [InlineData("Editor,Moderator,Author", 0)]
    public async Task ARemovedRole_ChangesTheSecurityStamp(string granted, int stamps)
    {
        // Arrange
        var user = new User { UserId = "u1", UserName = "ana", RoleNames = ["Editor", "Moderator"] };
        var userManager = new Mock<UserManager<IUser>>(Mock.Of<IUserStore<IUser>>(), null, null, null, null, null, null, null, null);
        userManager.Setup(manager => manager.AddToRoleAsync(user, It.IsAny<string>())).ReturnsAsync(IdentityResult.Success);
        userManager.Setup(manager => manager.RemoveFromRoleAsync(user, It.IsAny<string>())).ReturnsAsync(IdentityResult.Success);
        userManager.Setup(manager => manager.UpdateSecurityStampAsync(user)).ReturnsAsync(IdentityResult.Success);
        var roles = new Mock<IRoleService>();
        roles.Setup(service => service.GetRolesAsync()).ReturnsAsync([new Role { RoleName = "Editor" }, new Role { RoleName = "Moderator" }, new Role { RoleName = "Author" }]);
        var service = new LinkedUserService(
            userManager.Object,
            roles.Object,
            new UserLinkStore(Mock.Of<YSession>()),
            Mock.Of<IMemoryCache>(),
            new ShellSettings(),
            Mock.Of<IClock>(),
            NullLogger<LinkedUserService>.Instance);

        // Act
        await service.SyncRolesAsync(user, new UserLink(), granted.Split(','));

        // Assert
        userManager.Verify(manager => manager.UpdateSecurityStampAsync(user), Times.Exactly(stamps));
    }
}
