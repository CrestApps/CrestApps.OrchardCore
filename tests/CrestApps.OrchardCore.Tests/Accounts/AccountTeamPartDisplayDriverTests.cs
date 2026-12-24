using System.Security.Claims;
using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Accounts.Drivers;
using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Accounts.ViewModels;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Moq;
using OrchardCore.ContentManagement.Display.Models;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.Security;

namespace CrestApps.OrchardCore.Tests.Accounts;

/// <summary>
/// The account team editor. Being on an account's team opens its agreements and invoices to the "my accounts"
/// permissions, so only a user who may choose account teams changes it; editing the account is not enough.
/// </summary>
public sealed class AccountTeamPartDisplayDriverTests
{
    [Fact]
    public async Task UpdateAsync_ByAnEditorWithoutTheTeamPermission_KeepsTheTeam()
    {
        // Arrange: an account manager who may edit every account posts the editor with themselves on the team.
        var driver = CreateDriver(grants: []);
        var part = new AccountTeamPart { OwnerStaffId = "staff-owner", TeamStaffIds = ["staff-tech"] };

        // Act
        await driver.UpdateAsync(part, Context(new AccountTeamEditViewModel { OwnerStaffId = "staff-me", TeamStaffIds = ["staff-tech", "staff-me"] }));

        // Assert
        Assert.Equal("staff-owner", part.OwnerStaffId);
        Assert.Equal(["staff-tech"], part.TeamStaffIds);
    }

    [Fact]
    public async Task UpdateAsync_ByAUserWhoMayChooseAccountTeams_ChangesTheTeam()
    {
        // Arrange
        var driver = CreateDriver(grants: [AccountsPermissions.ManageAccountTeams.Name]);
        var part = new AccountTeamPart { OwnerStaffId = "staff-owner", TeamStaffIds = ["staff-tech"] };

        // Act
        await driver.UpdateAsync(part, Context(new AccountTeamEditViewModel { OwnerStaffId = "staff-new", TeamStaffIds = ["staff-tech,staff-new", "staff-other"] }));

        // Assert
        Assert.Equal("staff-new", part.OwnerStaffId);
        Assert.Equal(["staff-tech", "staff-other"], part.TeamStaffIds);
    }

    [Fact]
    public void ChoosingAccountTeams_IsSecurityCritical()
        => Assert.True(AccountsPermissions.ManageAccountTeams.IsSecurityCritical);

    private static AccountTeamPartDisplayDriver CreateDriver(string[] grants)
    {
        var authorization = new Mock<IAuthorizationService>();

        authorization
            .Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ReturnsAsync((ClaimsPrincipal _, object _, IEnumerable<IAuthorizationRequirement> requirements) =>
                requirements.OfType<PermissionRequirement>().All(requirement => grants.Contains(requirement.Permission.Name))
                    ? AuthorizationResult.Success()
                    : AuthorizationResult.Failed());

        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "account-manager")], "Test"));

        return new AccountTeamPartDisplayDriver(
            Mock.Of<IStaffDirectory>(),
            new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = user } },
            authorization.Object);
    }

    private static UpdatePartEditorContext Context(AccountTeamEditViewModel posted)
        => new(
            new ContentTypePartDefinition(nameof(AccountTeamPart), new ContentPartDefinition(nameof(AccountTeamPart)), []),
            PostedFormUpdateModel.CreateContext(posted));
}
