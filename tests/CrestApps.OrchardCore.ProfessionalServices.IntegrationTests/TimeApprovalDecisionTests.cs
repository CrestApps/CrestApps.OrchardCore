using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.TimeTracker;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.ProfessionalServices.IntegrationTests;

/// <summary>
/// The decisions of a period of time on a real tenant, with Approvals itself: an approval and a recall made at once, each
/// in its own session, leave one result, on the period, its time and its request; and a timesheet approval of the same
/// period leaves a pending request to its approvers.
/// </summary>
[Collection(ProfessionalServicesCollection.Name)]
public sealed class TimeApprovalDecisionTests
{
    // How often the two decisions race.
    private const int Rounds = 4;

    private readonly ProfessionalServicesTestHost _host;

    public TimeApprovalDecisionTests(ProfessionalServicesTestHost host)
    {
        _host = host;
    }

    [Fact]
    public async Task DecideInApprovals_AndRecall_AtOnce_LeaveOneResult()
    {
        // Arrange
        var tenant = await _host.CreateTenantAsync(TimeTrackerConstants.Features.Approvals);
        var world = await WorldAsync(tenant);

        for (var round = 0; round < Rounds; round++)
        {
            var submitted = await SubmitAsync(tenant, world);

            // Act: both sessions read the period and its request while it waits, as their pages do, then both go on.
            var read = new Barrier();
            var decide = _host.InTenantAsync(tenant, async services =>
            {
                var request = await ReadAsync(services, submitted);

                await read.WaitAsync();

                var result = await services.GetRequiredService<IApprovalService>().DecideAsync(request, await PrincipalAsync(services, world.LeadId), ApprovalDecisionKind.Approve, "Looks right.", TestContext.Current.CancellationToken);

                return result.Succeeded;
            });
            var recall = _host.InTenantAsync(tenant, async services =>
            {
                await ReadAsync(services, submitted);
                await read.WaitAsync();

                return (await services.GetRequiredService<ITimeApprovalService>().RecallAsync(submitted.ItemId, "admin", "One more entry.", TestContext.Current.CancellationToken)).Succeeded;
            });
            await Task.WhenAll(decide, recall);

            // Assert
            await AssertOneResultAsync(tenant, submitted, approved: await decide, recalled: await recall);

            if (await decide)
            {
                await RecallAsync(tenant, submitted.ItemId);
            }
        }
    }

    [Fact]
    public async Task ApproveAndRecall_AtOnce_LeaveOneResult()
    {
        // Arrange
        var tenant = await _host.CreateTenantAsync(TimeTrackerConstants.Features.Approvals);
        var world = await WorldAsync(tenant);

        for (var round = 0; round < Rounds; round++)
        {
            var submitted = await SubmitAsync(tenant, world);
            var read = new Barrier();

            // Act: the command without its request, and a recall.
            var approve = CommandAsync(service => service.ApproveAsync(submitted.ItemId, "manager", null, TestContext.Current.CancellationToken));
            var recall = CommandAsync(service => service.RecallAsync(submitted.ItemId, "admin", "One more entry.", TestContext.Current.CancellationToken));
            var results = await Task.WhenAll(approve, recall);
            var (approval, entries, _) = await StateAsync(tenant, submitted);

            // Assert
            Assert.Single(results, result => result.Succeeded);
            Assert.Equal(results[0].Succeeded, approval.Status is TimeApprovalStatus.Approved or TimeApprovalStatus.Posted);
            Assert.Equal(results[1].Succeeded, approval.Status == TimeApprovalStatus.Open);
            Assert.All(entries, entry => Assert.Equal(results[0].Succeeded ? submitted.ItemId : null, entry.ApprovalId));

            if (results[0].Succeeded)
            {
                await RecallAsync(tenant, submitted.ItemId);
            }

            Task<TimeApprovalResult> CommandAsync(Func<ITimeApprovalService, Task<TimeApprovalResult>> command)
                => _host.InTenantAsync(tenant, async services =>
                {
                    await ReadAsync(services, submitted);
                    await read.WaitAsync();

                    return await command(services.GetRequiredService<ITimeApprovalService>());
                });
        }
    }

    [Fact]
    public async Task DecideInApprovals_OnAPeriodRecalledSinceItWasRead_LeavesItOpen()
    {
        // Arrange
        var tenant = await _host.CreateTenantAsync(TimeTrackerConstants.Features.Approvals);
        var world = await WorldAsync(tenant);
        var submitted = await SubmitAsync(tenant, world);

        // Act: the approver's session read the period and its request, then its person recalls it, then the approver
        // approves.
        var decided = await _host.InTenantAsync(tenant, async services =>
        {
            var request = await ReadAsync(services, submitted);

            await RecallAsync(tenant, submitted.ItemId);

            return await services.GetRequiredService<IApprovalService>().DecideAsync(request, await PrincipalAsync(services, world.LeadId), ApprovalDecisionKind.Approve, null, TestContext.Current.CancellationToken);
        });

        // Assert
        await AssertOneResultAsync(tenant, submitted, approved: decided.Succeeded, recalled: true);
    }

    [Fact]
    public async Task Recall_OfASubmittedPeriod_KeepsWhoAndWhyOnceInItsHistory()
    {
        // Arrange
        var tenant = await _host.CreateTenantAsync(TimeTrackerConstants.Features.Approvals);
        var world = await WorldAsync(tenant);
        var submitted = await SubmitAsync(tenant, world);

        // Act
        await RecallAsync(tenant, submitted.ItemId);
        var (approval, _, request) = await StateAsync(tenant, submitted);

        // Assert
        var recalled = Assert.Single(approval.History, change => change.Action == TimeApprovalActions.Recalled);
        Assert.Equal(("admin", "Check the hours."), (recalled.By, recalled.Note));
        Assert.Equal((ApprovalStatus.Canceled, "Check the hours."), (request.Status, request.CancelReason));
    }

    [Fact]
    public async Task TimesheetApproval_LeavesAPendingRequestToItsApprovers()
    {
        // Arrange
        var tenant = await _host.CreateTenantAsync(TimeTrackerConstants.Features.Approvals);
        var world = await WorldAsync(tenant);
        var submitted = await SubmitAsync(tenant, world);

        // Act: the same period is approved in Workforce, and then its request in Approvals.
        var timesheet = await _host.InTenantAsync(tenant, services => services.GetRequiredService<ITimeApprovalService>()
            .ApprovePeriodAsync(world.AdminId, submitted.PeriodStart, submitted.PeriodEnd, TimeApprovalSources.Timesheet, "supervisor", TestContext.Current.CancellationToken));
        var (waiting, _, pending) = await StateAsync(tenant, submitted);
        var decided = await _host.InTenantAsync(tenant, async services => await services.GetRequiredService<IApprovalService>()
            .DecideAsync(await ReadAsync(services, submitted), await PrincipalAsync(services, world.LeadId), ApprovalDecisionKind.Approve, null, TestContext.Current.CancellationToken));
        var (approval, _, _) = await StateAsync(tenant, submitted);

        // Assert
        Assert.Equal(TimeApprovalErrors.RequestPending, timesheet.Code);
        Assert.Equal((TimeApprovalStatus.Submitted, ApprovalStatus.Pending), (waiting.Status, pending.Status));
        Assert.True(decided.Succeeded, string.Join(" ", decided.Errors));
        Assert.Equal((TimeApprovalStatus.Posted, TimeApprovalSources.Approvals, "lead"), (approval.Status, approval.ApprovedThrough, approval.DecidedBy));
    }

    // The period, its time and its request say the same, whichever came first.
    private async Task AssertOneResultAsync(TestTenant tenant, TimeApproval submitted, bool approved, bool recalled)
    {
        var (approval, entries, request) = await StateAsync(tenant, submitted);

        Assert.True(approved != recalled, $"approved: {approved}, recalled: {recalled}, period: {approval.Status}, request: {request.Status}");
        Assert.Equal(approved ? ApprovalStatus.Approved : ApprovalStatus.Canceled, request.Status);
        Assert.Equal(approved ? TimeApprovalStatus.Posted : TimeApprovalStatus.Open, approval.Status);
        Assert.NotEmpty(entries);
        Assert.All(entries, entry => Assert.Equal(
            approved ? (submitted.ItemId, TimeEntryApprovalState.Posted) : (null, TimeEntryApprovalState.Open),
            (entry.ApprovalId, entry.ApprovalState)));
    }

    private Task<(TimeApproval Approval, IReadOnlyList<TimeEntry> Entries, ApprovalRequest Request)> StateAsync(TestTenant tenant, TimeApproval submitted)
        => _host.InTenantAsync(tenant, async services => (
            await services.GetRequiredService<ITimeApprovalService>().FindByIdAsync(submitted.ItemId, TestContext.Current.CancellationToken),
            await services.GetRequiredService<ITimeTrackerService>().ListAsync(new TimeEntryQuery { UserIds = [submitted.UserId] }, TestContext.Current.CancellationToken),
            await services.GetRequiredService<IApprovalRequestManager>().FindByIdAsync(submitted.ApprovalRequestId, TestContext.Current.CancellationToken)));

    // Reads a waiting period and its request into a session, as the pages do before they change it.
    private static async Task<ApprovalRequest> ReadAsync(IServiceProvider services, TimeApproval submitted)
    {
        var approval = await services.GetRequiredService<ITimeApprovalService>().FindByIdAsync(submitted.ItemId, TestContext.Current.CancellationToken);
        var request = await services.GetRequiredService<IApprovalRequestManager>().FindByIdAsync(submitted.ApprovalRequestId, TestContext.Current.CancellationToken);

        Assert.Equal((TimeApprovalStatus.Submitted, ApprovalStatus.Pending), (approval.Status, request.Status));

        return request;
    }

    private async Task RecallAsync(TestTenant tenant, string approvalId)
    {
        var recalled = await _host.InTenantAsync(tenant, services => services.GetRequiredService<ITimeApprovalService>().RecallAsync(approvalId, "admin", "Check the hours.", TestContext.Current.CancellationToken));

        Assert.True(recalled.Succeeded, string.Join(" ", recalled.Errors));
    }

    private async Task<TimeApproval> SubmitAsync(TestTenant tenant, World world)
    {
        var submitted = await _host.InTenantAsync(tenant, services => services.GetRequiredService<ITimeApprovalService>().SubmitAsync(world.AdminId, world.Day, null, TestContext.Current.CancellationToken));

        Assert.True(submitted.Succeeded, string.Join(" ", submitted.Errors));

        return submitted.Approval;
    }

    private static async Task<System.Security.Claims.ClaimsPrincipal> PrincipalAsync(IServiceProvider services, string userId)
    {
        var user = await services.GetRequiredService<UserManager<IUser>>().FindByIdAsync(userId);

        return await services.GetRequiredService<IUserClaimsPrincipalFactory<IUser>>().CreateAsync(user);
    }

    // Two entries of the administrator's yesterday in a stage that isn't billed, and a second administrator who decides.
    private Task<World> WorldAsync(TestTenant tenant)
        => _host.InTenantAsync(tenant, async services =>
        {
            var users = services.GetRequiredService<UserManager<IUser>>();
            var admin = (User)await users.FindByNameAsync(TestSiteLogin.UserName);
            var created = await users.CreateAsync(new User { UserName = "lead", Email = "lead@example.com", EmailConfirmed = true, RoleNames = ["Administrator"] }, TestSiteLogin.Password);

            Assert.True(created.Succeeded, string.Join(" ", created.Errors.Select(error => error.Description)));

            var stages = services.GetRequiredService<ITimeStageManager>();
            var stage = await stages.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

            stage.Name = "Not billed " + Guid.NewGuid().ToString("n")[..6];
            await stages.CreateAsync(stage, TestContext.Current.CancellationToken);

            var yesterday = services.GetRequiredService<IClock>().UtcNow.Date.AddDays(-1);
            var tracker = services.GetRequiredService<ITimeTrackerService>();

            foreach (var hour in new[] { 13, 15 })
            {
                var added = await tracker.AddAsync(new TimeEntry
                {
                    UserId = admin.UserId,
                    UserName = admin.UserName,
                    StageId = stage.ItemId,
                    StartUtc = DateTime.SpecifyKind(yesterday.AddHours(hour), DateTimeKind.Utc),
                    EndUtc = DateTime.SpecifyKind(yesterday.AddHours(hour).AddMinutes(30), DateTimeKind.Utc),
                    Source = TimeTrackerConstants.Sources.Manager,
                }, "admin", "Internal work.", TestContext.Current.CancellationToken);

                Assert.True(added.Succeeded, string.Join(" ", added.Errors));
            }

            return new World(admin.UserId, ((User)await users.FindByNameAsync("lead")).UserId, DateOnly.FromDateTime(yesterday));
        });

    private sealed record World(string AdminId, string LeadId, DateOnly Day);

    // Lets two sessions go on once both have read, so both work on what they read before the other's change.
    private sealed class Barrier
    {
        private readonly TaskCompletionSource _both = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _waiting = 2;

        public Task WaitAsync()
        {
            if (Interlocked.Decrement(ref _waiting) == 0)
            {
                _both.TrySetResult();
            }

            return _both.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        }
    }
}
