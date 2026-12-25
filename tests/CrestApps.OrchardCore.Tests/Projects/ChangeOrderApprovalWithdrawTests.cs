using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using CrestApps.OrchardCore.Projects;
using CrestApps.OrchardCore.Projects.ChangeOrders;
using CrestApps.OrchardCore.Projects.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace CrestApps.OrchardCore.Tests.Projects;

/// <summary>
/// A change order decided outside Approvals, such as by the customer in the portal, withdraws its pending approval
/// request through Approvals, so approvers are not left with a request for something already decided.
/// </summary>
public sealed class ChangeOrderApprovalWithdrawTests
{
    private readonly Mock<IApprovalService> _approvals = new();
    private readonly Mock<IApprovalRequestManager> _requests = new();

    [Theory]
    [InlineData(ChangeOrderStatus.Applied)]
    [InlineData(ChangeOrderStatus.Approved)]
    [InlineData(ChangeOrderStatus.Rejected)]
    public async Task ChangeOrderDecidedElsewhere_CancelsItsPendingRequest(ChangeOrderStatus status)
    {
        // Arrange
        var pending = new ApprovalRequest { ItemId = "request-1", SubjectKind = ProjectsConstants.ApprovalTypes.ChangeOrder, SubjectId = "co-1", Status = ApprovalStatus.Pending };
        _requests.Setup(manager => manager.FindPendingAsync(ProjectsConstants.ApprovalTypes.ChangeOrder, "co-1", null, It.IsAny<CancellationToken>())).ReturnsAsync(pending);
        _approvals.Setup(service => service.CancelAsync(pending, It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);

        // Act
        await Observer().OnChangeOrderChangedAsync(Project(), ChangeOrder(status), TestContext.Current.CancellationToken);

        // Assert
        _approvals.Verify(service => service.CancelAsync(pending, It.Is<string>(reason => reason.Contains("Casey Customer", StringComparison.Ordinal)), It.IsAny<CancellationToken>()), Times.Once());
        _approvals.Verify(service => service.RequestAsync(It.IsAny<ApprovalSubmission>(), It.IsAny<System.Security.Claims.ClaimsPrincipal>(), It.IsAny<CancellationToken>()), Times.Never());
    }

    [Fact]
    public async Task ChangeOrderDecidedThroughItsRequest_HasNothingToCancel()
    {
        // Arrange: the approvers' decision closed the request before the change order moved.
        _requests.Setup(manager => manager.FindPendingAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync((ApprovalRequest)null);

        // Act
        await Observer().OnChangeOrderChangedAsync(Project(), ChangeOrder(ChangeOrderStatus.Applied), TestContext.Current.CancellationToken);

        // Assert
        _approvals.Verify(service => service.CancelAsync(It.IsAny<ApprovalRequest>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never());
    }

    private ChangeOrderApprovalRequestObserver Observer()
    {
        var services = new ServiceCollection()
            .AddSingleton(_approvals.Object)
            .AddSingleton(_requests.Object)
            .AddSingleton<IHttpContextAccessor>(new HttpContextAccessor())
            .AddSingleton<ILogger<ChangeOrderApprovalRequestObserver>>(NullLogger<ChangeOrderApprovalRequestObserver>.Instance)
            .BuildServiceProvider();

        return ActivatorUtilities.CreateInstance<ChangeOrderApprovalRequestObserver>(services);
    }

    private static Project Project()
        => new() { ItemId = "project-1", Number = "PRJ-1", Name = "Office move", Currency = "USD" };

    private static ChangeOrder ChangeOrder(ChangeOrderStatus status)
        => new() { ItemId = "co-1", ProjectId = "project-1", Number = "CO-1", Title = "Extra room", Status = status, DecidedBy = "Casey Customer" };
}
