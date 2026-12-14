using CrestApps.Core.Models;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.Identity;
using Moq;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Tests.Approvals;

/// <summary>
/// A delegation names its approver and its delegate by user id; its rules refuse a person who isn't a user of the site,
/// so a recipe is refused what the editor is, and show both by their current user names.
/// </summary>
public sealed class ApprovalDelegationUsersHandlerTests
{
    [Theory]
    [InlineData("gone", "sam-id", nameof(ApprovalDelegation.DelegatorUserId))]
    [InlineData("pat-id", "gone", nameof(ApprovalDelegation.DelegateUserId))]
    public async Task ValidatingAsync_APersonWhoIsNotAUser_IsRefusedOnTheirField(string delegatorUserId, string delegateUserId, string member)
    {
        // Arrange
        var context = new ValidatingContext<ApprovalDelegation>(new ApprovalDelegation { DelegatorUserId = delegatorUserId, DelegateUserId = delegateUserId });

        // Act
        await Handler().ValidatingAsync(context, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(context.Result.Succeeded);
        Assert.Equal(member, Assert.Single(Assert.Single(context.Result.Errors).MemberNames));
    }

    [Fact]
    public async Task ValidatingAsync_TwoUsers_AreAllowed_AndShownByTheirUserNames()
    {
        // Arrange
        var delegation = new ApprovalDelegation { DelegatorUserId = "pat-id", DelegatorName = "old", DelegateUserId = "sam-id" };
        var context = new ValidatingContext<ApprovalDelegation>(delegation);

        // Act
        await Handler().ValidatingAsync(context, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(context.Result.Succeeded);
        Assert.Equal(("pat", "sam"), (delegation.DelegatorName, delegation.DelegateName));
    }

    private static ApprovalDelegationUsersHandler Handler()
    {
        var users = new Mock<UserManager<IUser>>(Mock.Of<IUserStore<IUser>>(), null, null, null, null, null, null, null, null);

        users.Setup(manager => manager.FindByIdAsync("pat-id")).ReturnsAsync(Mock.Of<IUser>(user => user.UserName == "pat"));
        users.Setup(manager => manager.FindByIdAsync("sam-id")).ReturnsAsync(Mock.Of<IUser>(user => user.UserName == "sam"));

        return new ApprovalDelegationUsersHandler(users.Object, new PassThroughStringLocalizer<ApprovalDelegationUsersHandler>());
    }
}
