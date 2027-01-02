using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using CrestApps.OrchardCore.Projects;
using CrestApps.OrchardCore.Projects.ChangeOrders;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace CrestApps.OrchardCore.Tests.Projects;

/// <summary>
/// A change order decided outside Approvals, such as by the customer in the portal, withdraws its pending approval
/// request through Approvals, so approvers are not left with a request for something already decided; while a request
/// waits, nobody decides the change order anywhere else.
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

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ChangeOrderWaitingInApprovals_IsDecidedOnlyThere(bool approve)
    {
        // Arrange: a submitted change order whose request still has a stage to go.
        var pending = new ApprovalRequest { ItemId = "request-1", Status = ApprovalStatus.Pending };
        _requests.Setup(manager => manager.FindPendingAsync(ProjectsConstants.ApprovalTypes.ChangeOrder, It.IsAny<string>(), null, It.IsAny<CancellationToken>())).ReturnsAsync(() => pending);

        await using var kit = await ProjectsKit.CreateAsync(services => services
            .AddSingleton(_requests.Object)
            .AddLocalization()
            .AddChangeOrderDecisionCheck<ChangeOrderPendingApprovalCheck>());
        var project = await kit.AddProjectAsync();
        var id = await kit.RunAsync(async services =>
        {
            var service = services.GetRequiredService<IChangeOrderService>();
            var created = await service.CreateAsync(new ChangeOrder { ProjectId = project.ItemId, Title = "Extra room", AmountDelta = 900m }, TestContext.Current.CancellationToken);

            Assert.True(created.Succeeded, string.Join(" ", created.Errors));
            Assert.True((await service.SubmitAsync(created.Value.ItemId, null, TestContext.Current.CancellationToken)).Succeeded);

            return created.Value.ItemId;
        });

        // Act: someone decides it elsewhere, then the approvers do, which closes the request first.
        var elsewhere = await kit.RunAsync(services => DecideAsync(services, "customer"));
        var lines = (await kit.RunAsync(services => services.GetRequiredService<IProjectService>().FindAsync(project.ItemId, TestContext.Current.CancellationToken))).BudgetLines.Count;

        pending = null;

        var approvers = await kit.RunAsync(services => DecideAsync(services, "finance"));

        // Assert
        Assert.False(elsewhere.Succeeded);
        Assert.Equal(0, lines);
        Assert.True(approvers.Succeeded, string.Join(" ", approvers.Errors));
        Assert.Equal((approve ? ChangeOrderStatus.Applied : ChangeOrderStatus.Rejected, "finance"), (approvers.Value.Status, approvers.Value.DecidedBy));

        Task<ProjectResult<ChangeOrder>> DecideAsync(IServiceProvider services, string actor)
            => approve
                ? services.GetRequiredService<IChangeOrderService>().ApproveAsync(id, null, actor, null, TestContext.Current.CancellationToken)
                : services.GetRequiredService<IChangeOrderService>().RejectAsync(id, null, actor, null, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task WithdrawnChangeOrder_IsADraftAgain_AndDecidedByNobody()
    {
        // Arrange
        await using var kit = await ProjectsKit.CreateAsync();
        var project = await kit.AddProjectAsync();
        var id = await kit.RunAsync(async services =>
        {
            var service = services.GetRequiredService<IChangeOrderService>();
            var created = await service.CreateAsync(new ChangeOrder { ProjectId = project.ItemId, Title = "Extra room", AmountDelta = 900m }, TestContext.Current.CancellationToken);

            Assert.True((await service.SubmitAsync(created.Value.ItemId, null, TestContext.Current.CancellationToken)).Succeeded);

            return created.Value.ItemId;
        });

        // Act
        var withdrawn = await kit.RunAsync(services => services.GetRequiredService<IChangeOrderService>().WithdrawAsync(id, TestContext.Current.CancellationToken));
        var approved = await kit.RunAsync(services => services.GetRequiredService<IChangeOrderService>().ApproveAsync(id, null, "customer", null, TestContext.Current.CancellationToken));

        // Assert
        Assert.True(withdrawn.Succeeded, string.Join(" ", withdrawn.Errors));
        Assert.Equal((ChangeOrderStatus.Draft, (DateTime?)null), (withdrawn.Value.Status, withdrawn.Value.SubmittedUtc));
        Assert.False(approved.Succeeded);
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
