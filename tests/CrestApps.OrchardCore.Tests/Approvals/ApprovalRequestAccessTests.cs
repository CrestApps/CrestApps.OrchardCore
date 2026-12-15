using System.Security.Claims;
using CrestApps.OrchardCore.Approvals;
using CrestApps.OrchardCore.Approvals.Core.Services;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using CrestApps.OrchardCore.SourceAccess;
using CrestApps.OrchardCore.Tests.Doubles;
using Moq;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tests.Approvals;

/// <summary>
/// Who may open and withdraw a request on Approvals › Requests, which moved from <c>ApprovalRequestsController</c> into
/// <see cref="ApprovalRequestAccess"/>. These pin what the page did before the move: the requester and those who decided
/// a stage keep seeing it, those who may decide it see it, anyone else needs View approval requests and access to the
/// subject at the level asked; and only a pending request is withdrawn, by its requester or by someone who manages
/// requests and may manage its subject.
/// </summary>
public sealed class ApprovalRequestAccessTests
{
    private const string SubjectKind = "PayRun";
    private const string Scope = "group-a";

    private readonly Mock<IApprovalService> _approvals = new();
    private readonly Mock<ISourceAccessService> _access = new();

    /// <summary>
    /// The requester sees the request without any permission, and nothing else is asked.
    /// </summary>
    [Fact]
    public async Task CanSeeAsync_WhenTheUserIsTheRequester_LetsThemSeeIt()
    {
        // Arrange
        var access = Create();
        var request = Request(requester: "ana-id");

        // Act
        var canSee = await access.CanSeeAsync(request, TestSecurity.User("ana"), SourceAccessLevel.Manage, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(canSee);
        _approvals.Verify(service => service.GetEligibilityAsync(It.IsAny<ApprovalRequest>(), It.IsAny<ClaimsPrincipal>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// Someone who decided a stage of the request keeps seeing it.
    /// </summary>
    [Fact]
    public async Task CanSeeAsync_WhenTheUserDecidedAStage_LetsThemSeeIt()
    {
        // Arrange
        var access = Create();
        var request = Request(requester: "ana-id");
        request.Decisions.Add(new ApprovalDecision { UserId = "ben-id" });

        // Act
        var canSee = await access.CanSeeAsync(request, TestSecurity.User("ben"), SourceAccessLevel.View, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(canSee);
    }

    /// <summary>
    /// Someone who may decide the request sees it without the View permission.
    /// </summary>
    [Fact]
    public async Task CanSeeAsync_WhenTheUserMayDecideIt_LetsThemSeeIt()
    {
        // Arrange
        var access = Create();
        var request = Request(requester: "ana-id");
        _approvals
            .Setup(service => service.GetEligibilityAsync(request, It.IsAny<ClaimsPrincipal>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ApprovalEligibility(true, null));

        // Act
        var canSee = await access.CanSeeAsync(request, TestSecurity.User("cid"), SourceAccessLevel.Manage, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(canSee);
        _access.Verify(service => service.CanAccessAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<SourceAccessLevel>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// Anyone else sees the request only with View approval requests and access to its subject at the level asked.
    /// </summary>
    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    public async Task CanSeeAsync_ForAnyoneElse_NeedsThePermissionAndAccessToTheSubject(bool granted, bool hasAccess, bool expected)
    {
        // Arrange
        var access = Create(granted ? new[] { ApprovalsPermissions.ViewApprovalRequests } : []);
        var request = Request(requester: "ana-id");
        var user = TestSecurity.User("dee");
        NotEligible();
        _access
            .Setup(service => service.CanAccessAsync(user, SubjectKind, Scope, SourceAccessLevel.View, It.IsAny<CancellationToken>()))
            .ReturnsAsync(hasAccess);

        // Act
        var canSee = await access.CanSeeAsync(request, user, SourceAccessLevel.View, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(expected, canSee);
    }

    /// <summary>
    /// The subject's access is asked at the level the page asked for, so View access doesn't open a request to manage.
    /// </summary>
    [Fact]
    public async Task CanSeeAsync_AsksTheSubjectsAccessAtTheLevelAsked()
    {
        // Arrange
        var access = Create([ApprovalsPermissions.ViewApprovalRequests]);
        var request = Request(requester: "ana-id");
        var user = TestSecurity.User("dee");
        NotEligible();
        _access
            .Setup(service => service.CanAccessAsync(user, SubjectKind, Scope, SourceAccessLevel.View, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        // Act
        var canManage = await access.CanSeeAsync(request, user, SourceAccessLevel.Manage, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(canManage);
        _access.Verify(service => service.CanAccessAsync(user, SubjectKind, Scope, SourceAccessLevel.Manage, It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// The requester withdraws their own pending request without any permission.
    /// </summary>
    [Fact]
    public async Task CanWithdrawAsync_WhenTheRequesterWithdrawsAPendingRequest_LetsThem()
    {
        // Arrange
        var access = Create();
        var request = Request(requester: "ana-id");

        // Act
        var canWithdraw = await access.CanWithdrawAsync(request, TestSecurity.User("ana"), TestContext.Current.CancellationToken);

        // Assert
        Assert.True(canWithdraw);
    }

    /// <summary>
    /// Someone else withdraws a pending request only with Manage approval requests and Manage access to its subject.
    /// </summary>
    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    public async Task CanWithdrawAsync_ForSomeoneElse_NeedsTheManagePermissionAndManageAccess(bool granted, bool hasAccess, bool expected)
    {
        // Arrange
        var access = Create(granted ? new[] { ApprovalsPermissions.ManageApprovalRequests } : []);
        var request = Request(requester: "ana-id");
        var user = TestSecurity.User("eve");
        _access
            .Setup(service => service.CanAccessAsync(user, SubjectKind, Scope, SourceAccessLevel.Manage, It.IsAny<CancellationToken>()))
            .ReturnsAsync(hasAccess);

        // Act
        var canWithdraw = await access.CanWithdrawAsync(request, user, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(expected, canWithdraw);
    }

    /// <summary>
    /// A request that is no longer pending can't be withdrawn, not even by its requester or a manager.
    /// </summary>
    [Theory]
    [InlineData(ApprovalStatus.Approved)]
    [InlineData(ApprovalStatus.Rejected)]
    [InlineData(ApprovalStatus.Canceled)]
    public async Task CanWithdrawAsync_WhenTheRequestIsNotPending_RefusesEveryone(ApprovalStatus status)
    {
        // Arrange
        var access = Create([ApprovalsPermissions.ManageApprovalRequests]);
        var request = Request(requester: "ana-id");
        request.Status = status;
        _access
            .Setup(service => service.CanAccessAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<SourceAccessLevel>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        // Act
        var requester = await access.CanWithdrawAsync(request, TestSecurity.User("ana"), TestContext.Current.CancellationToken);
        var manager = await access.CanWithdrawAsync(request, TestSecurity.User("eve"), TestContext.Current.CancellationToken);

        // Assert
        Assert.False(requester);
        Assert.False(manager);
    }

    private ApprovalRequestAccess Create(params Permission[] grants)
        => new(_approvals.Object, TestSecurity.Granting(grants), _access.Object);

    private void NotEligible()
        => _approvals
            .Setup(service => service.GetEligibilityAsync(It.IsAny<ApprovalRequest>(), It.IsAny<ClaimsPrincipal>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ApprovalEligibility(false, "Not an approver."));

    private static ApprovalRequest Request(string requester)
        => new()
        {
            ItemId = "request-1",
            SubjectKind = SubjectKind,
            AccessScope = Scope,
            RequesterUserId = requester,
            Status = ApprovalStatus.Pending,
        };
}
