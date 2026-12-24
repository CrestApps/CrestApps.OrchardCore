using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.Approvals;
using CrestApps.OrchardCore.Approvals.AI;
using CrestApps.OrchardCore.Tests.AI.Access;
using CrestApps.OrchardCore.Tests.Doubles;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tests.Approvals.AI;

/// <summary>
/// The approvals tools open a request for the people its page opens for. The all view holds every request, so it needs the
/// right to see all of them, or all of the type the call names.
/// </summary>
public sealed class ApprovalsToolAccessTests
{
    private static readonly Permission _view = ApprovalsPermissions.ViewApprovalRequests;

    [Theory]
    [InlineData(null)]
    [InlineData("waitingForMe")]
    [InlineData("MINE")]
    public async Task TheCallersOwnRequests_NeedOnlyTheAdmin(string view)
    {
        // Arrange
        var context = new ApprovalsTestContext(ApprovalsAIToolHarness.PayRunAccess());
        var arguments = new Dictionary<string, object> { ["view"] = view };

        // Act
        var allowed = await DecideAsync(ListApprovalRequestsTool.TheName, ApprovalsAIToolHarness.As(context, "lee"), arguments);
        var withoutAdmin = await DecideAsync(ListApprovalRequestsTool.TheName, ApprovalsAIToolHarness.Services(context, TestSecurity.User("lee")), arguments);

        // Assert
        Assert.True(allowed.IsAllowed);
        Assert.False(withoutAdmin.IsAllowed);
    }

    [Fact]
    public async Task EveryRequest_NeedsToViewRequests_AndTheRecordsTheyAreAbout()
    {
        // Arrange: nobody here may see every pay run; anybody may see the expenses.
        var restricted = new ApprovalsTestContext(ApprovalsAIToolHarness.PayRunAccess());
        restricted.Types.Others["Expense"] = new RecordingSubjectHandler();
        var open = new ApprovalsTestContext();

        // Act
        var all = await ListAllAsync(open, null, _view);
        var withoutPermission = await ListAllAsync(open, null);
        var withPayRuns = await ListAllAsync(restricted, null, _view);
        var payRuns = await ListAllAsync(restricted, "PayRun", _view);
        var expenses = await ListAllAsync(restricted, "expense", _view);
        var unknownType = await ListAllAsync(restricted, "Nothing", _view);

        // Assert
        Assert.True(all.IsAllowed);
        Assert.False(withoutPermission.IsAllowed);
        Assert.False(withPayRuns.IsAllowed);
        Assert.False(payRuns.IsAllowed);
        Assert.True(expenses.IsAllowed);
        Assert.False(unknownType.IsAllowed);

        static Task<AIToolAccessDecision> ListAllAsync(ApprovalsTestContext context, string type, params Permission[] grants)
            => DecideAsync(ListApprovalRequestsTool.TheName, ApprovalsAIToolHarness.As(context, "lee", grants), new() { ["view"] = "all", ["type"] = type });
    }

    [Theory]
    [InlineData(GetApprovalRequestTool.TheName)]
    [InlineData(DecideApprovalRequestTool.TheName)]
    public async Task ARequest_OpensForWhoAskedForIt_AndWhoDecidesIt(string toolName)
    {
        // Arrange: Pat may decide group A's pay runs, Lee none of them, and Riley asked.
        var context = new ApprovalsTestContext(ApprovalsAIToolHarness.PayRunAccess());
        context.Policy();
        var request = await context.RequestAsync(scope: ApprovalsAIToolHarness.GroupA);

        // Act
        var requester = await OpenAsync("riley", request.ItemId);
        var approver = await OpenAsync("pat", request.ItemId);
        var colleague = await OpenAsync("lee", request.ItemId, _view);
        var missing = await OpenAsync("lee", "gone", _view);

        // Assert
        Assert.True(requester.IsAllowed);
        Assert.True(approver.IsAllowed);
        Assert.False(colleague.IsAllowed);
        Assert.Equal(colleague.Reason.Replace(request.ItemId, "gone", StringComparison.Ordinal), missing.Reason);

        Task<AIToolAccessDecision> OpenAsync(string userName, string id, params Permission[] grants)
            => DecideAsync(toolName, ApprovalsAIToolHarness.As(context, userName, grants), new() { ["requestId"] = id, ["decision"] = "approve" });
    }

    [Fact]
    public async Task AVisitor_IsRefused()
    {
        // Arrange
        var services = ApprovalsAIToolHarness.Services(new ApprovalsTestContext(), ApprovalsAIToolHarness.Anonymous(), [.. ApprovalsAIToolHarness.Admin, _view]);

        // Act & Assert
        Assert.False((await DecideAsync(ListApprovalRequestsTool.TheName, services, [])).IsAllowed);
    }

    private static async Task<AIToolAccessDecision> DecideAsync(string toolName, IServiceProvider services, Dictionary<string, object> arguments)
        => await AIToolAccessTestServices.DecideAsync(toolName, services, arguments);
}
