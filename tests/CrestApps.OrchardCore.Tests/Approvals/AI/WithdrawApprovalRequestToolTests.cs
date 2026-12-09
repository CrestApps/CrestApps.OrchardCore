using CrestApps.OrchardCore.Approvals;
using CrestApps.OrchardCore.Approvals.AI;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Tests.Doubles;

namespace CrestApps.OrchardCore.Tests.Approvals.AI;

/// <summary>
/// <c>withdrawApprovalRequest</c> withdraws as the Withdraw button does: only a request that opens for the person at the
/// Manage level, and then only for its requester or someone who manages approval requests and may act on its record.
/// The request closes as withdrawn with the reason, the subject's handler is told, and the tool asks for approval
/// because a withdrawn request can't be reopened.
/// </summary>
public sealed class WithdrawApprovalRequestToolTests
{
    [Fact]
    public async Task RefusesACallerWhoIsNotSignedIn_OrWithoutTheAdminPermission()
    {
        // Arrange
        var (context, payRun, _) = await SeedAsync();
        var arguments = new Dictionary<string, object> { ["requestId"] = payRun.ItemId, ["reason"] = "Wrong totals." };

        // Act
        var anonymous = await ApprovalsAIToolHarness.InvokeAsync(new WithdrawApprovalRequestTool(), ApprovalsAIToolHarness.Services(context, ApprovalsAIToolHarness.Anonymous(), ApprovalsAIToolHarness.Admin), arguments);
        var noAdmin = await ApprovalsAIToolHarness.InvokeAsync(new WithdrawApprovalRequestTool(), ApprovalsAIToolHarness.Services(context, TestSecurity.User("riley"), ApprovalsPermissions.ManageApprovalRequests), arguments);

        // Assert
        Assert.Equal(ApprovalsAIToolBase.NotAllowedMessage, anonymous);
        Assert.Equal(ApprovalsAIToolBase.NotAllowedMessage, noAdmin);
        Assert.Equal(ApprovalStatus.Pending, (await FindAsync(context, payRun)).Status);
    }

    [Fact]
    public async Task ARequestThePersonMayNotActOn_IsAnsweredAsOneThatDoesNotExist_AndStaysPending()
    {
        // Arrange: no rule names Sam, and Sam did not ask for it.
        var (context, payRun, subject) = await SeedAsync();

        // Act
        var result = await WithdrawAsync(context, "sam", payRun.ItemId, "Not needed.");

        // Assert
        Assert.Equal($"Nothing was withdrawn: no approval request has the id '{payRun.ItemId}' that you can act on. Use listApprovalRequests to find it.", result);
        Assert.Equal(ApprovalStatus.Pending, (await FindAsync(context, payRun)).Status);
        Assert.Empty(subject.Closed);
    }

    [Fact]
    public async Task TheRequester_Withdraws_WithTheReason_AndTheSubjectsHandlerIsTold()
    {
        // Arrange
        var (context, payRun, subject) = await SeedAsync();

        // Act
        var result = ApprovalsAIToolHarness.Json(await WithdrawAsync(context, "riley", payRun.ItemId, "The overtime is missing."));
        var stored = await FindAsync(context, payRun);

        // Assert
        Assert.True(result.GetProperty("withdrawn").GetBoolean());
        Assert.Equal("canceled", result.GetProperty("status").GetString());
        Assert.Equal("The overtime is missing.", result.GetProperty("withdrawReason").GetString());
        Assert.Equal("The request was withdrawn.", result.GetProperty("message").GetString());
        Assert.EndsWith("-05:00", result.GetProperty("withdrawnAt").GetString(), StringComparison.Ordinal);
        Assert.True(result.TryGetProperty("note", out _));
        Assert.Equal(ApprovalStatus.Canceled, stored.Status);
        Assert.Equal("The overtime is missing.", stored.CancelReason);
        Assert.Equal(ApprovalStatus.Canceled, Assert.Single(subject.Closed));
    }

    [Fact]
    public async Task AnApproverWhoDidNotAsk_AndDoesNotManageRequests_IsRefused()
    {
        // Arrange: Pat may decide it, so it opens for Pat, but Pat neither asked for it nor manages requests.
        var (context, payRun, subject) = await SeedAsync();

        // Act
        var result = await WithdrawAsync(context, "pat", payRun.ItemId, "Not needed.");

        // Assert
        Assert.Equal("Nothing was withdrawn: only the person who asked for it, or someone who manages approval requests and may act on its record, can withdraw it.", result);
        Assert.Equal(ApprovalStatus.Pending, (await FindAsync(context, payRun)).Status);
        Assert.Empty(subject.Closed);
    }

    [Fact]
    public async Task SomeoneWhoManagesRequests_AndMayActOnTheRecord_Withdraws()
    {
        // Arrange: Kim manages requests and may act on group A's pay runs.
        var (context, payRun, _) = await SeedAsync();

        // Act
        var result = ApprovalsAIToolHarness.Json(await WithdrawAsync(context, "kim", payRun.ItemId, "Replaced by a corrected run.", ApprovalsPermissions.ManageApprovalRequests));

        // Assert
        Assert.True(result.GetProperty("withdrawn").GetBoolean());
        Assert.Equal(ApprovalStatus.Canceled, (await FindAsync(context, payRun)).Status);
    }

    [Fact]
    public async Task AReason_IsRequired()
    {
        // Arrange
        var (context, payRun, _) = await SeedAsync();

        // Act
        var result = await ApprovalsAIToolHarness.InvokeAsync(new WithdrawApprovalRequestTool(), ApprovalsAIToolHarness.As(context, "riley"), new Dictionary<string, object> { ["requestId"] = payRun.ItemId });

        // Assert
        Assert.Equal("Nothing was withdrawn: give the reason, in the user's own words.", result);
        Assert.Equal(ApprovalStatus.Pending, (await FindAsync(context, payRun)).Status);
    }

    [Fact]
    public async Task ADecidedRequest_IsNotWithdrawn()
    {
        // Arrange
        var (context, payRun, _) = await SeedAsync();

        Assert.True((await context.Service.DecideAsync(payRun, TestSecurity.User("pat"), ApprovalDecisionKind.Approve, null, TestContext.Current.CancellationToken)).Succeeded);

        // Act
        var result = await WithdrawAsync(context, "riley", payRun.ItemId, "Too late.");

        // Assert
        Assert.Equal("Nothing was withdrawn: the request is already approved.", result);
        Assert.Equal(ApprovalStatus.Approved, (await FindAsync(context, payRun)).Status);
    }

    [Fact]
    public void IsRegisteredWithItsTexts_AndAsksForApproval()
    {
        // Act
        var tool = ApprovalsAIToolHarness.GetTools()[WithdrawApprovalRequestTool.TheName];

        // Assert
        Assert.Equal(WithdrawApprovalRequestTool.TheName, new WithdrawApprovalRequestTool().Name);
        Assert.Equal("Withdraw Approval Request", tool.Title);
        Assert.False(string.IsNullOrWhiteSpace(tool.Description));
        Assert.Equal("Approvals", tool.Category);
        Assert.True(tool.IsSelectable());
        Assert.True(tool.RequiresApproval);
    }

    // A pay run of group A, which Pat and Kim may act on; Riley asked for it. The subject's handler records how its
    // requests close.
    private static async Task<(ApprovalsTestContext Context, ApprovalRequest PayRun, RecordingSubjectHandler Subject)> SeedAsync()
    {
        var context = new ApprovalsTestContext(ApprovalsAIToolHarness.PayRunAccess());
        var subject = new RecordingSubjectHandler();

        context.Handlers.Add(subject);
        context.Policy();

        return (context, await context.RequestAsync(subjectId: "run-a", scope: ApprovalsAIToolHarness.GroupA), subject);
    }

    private static Task<string> WithdrawAsync(ApprovalsTestContext context, string userName, string requestId, string reason, params global::OrchardCore.Security.Permissions.Permission[] grants)
        => ApprovalsAIToolHarness.InvokeAsync(
            new WithdrawApprovalRequestTool(),
            ApprovalsAIToolHarness.As(context, userName, grants),
            new Dictionary<string, object> { ["requestId"] = requestId, ["reason"] = reason });

    private static async Task<ApprovalRequest> FindAsync(ApprovalsTestContext context, ApprovalRequest request)
        => await context.Store.FindByIdAsync(request.ItemId, TestContext.Current.CancellationToken);
}
