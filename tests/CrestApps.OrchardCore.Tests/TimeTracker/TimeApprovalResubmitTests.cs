using System.Security.Claims;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using CrestApps.OrchardCore.TimeTracker.Core.Services;
using CrestApps.OrchardCore.TimeTracker.Models;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using YesSql;

namespace CrestApps.OrchardCore.Tests.TimeTracker;

/// <summary>
/// A period submitted again after it was recalled: Approvals commits the new request inside the submission, which lets
/// go of the stored approval read before it, so the submission must save the approval it reads again, not a second copy.
/// </summary>
public sealed class TimeApprovalResubmitTests
{
    [Fact]
    public async Task Resubmit_AfterRecall_KeepsOneApprovalForThePeriod()
    {
        // Arrange: Approvals commits the unit of work when it stores a request, as the real service does.
        await using var kit = await TimeApprovalKit.CreateAsync(configure: services => services.AddScoped(CommittingApprovals));
        var monday = new DateTime(2026, 12, 14, 14, 0, 0, DateTimeKind.Utc);

        Assert.True((await kit.AddAsync("e1", monday, 120)).Succeeded);

        var first = await kit.SubmitAsync(DateOnly.FromDateTime(monday));
        Assert.True(first.Succeeded, string.Join(" ", first.Errors));
        Assert.True((await kit.RecallAsync(first.Approval.ItemId)).Succeeded);
        Assert.True((await kit.AddAsync("e2", monday.AddHours(3), 60)).Succeeded);

        // Act
        var second = await kit.SubmitAsync(DateOnly.FromDateTime(monday));

        // Assert
        Assert.True(second.Succeeded, string.Join(" ", second.Errors));

        var stored = await kit.Harness.RunAsync(services => services.GetRequiredService<TimeApprovalStore>().ListByUsersAsync([TimeApprovalKit.UserId], 10, TestContext.Current.CancellationToken), commit: false);
        var approval = Assert.Single(stored);
        Assert.Equal((first.Approval.ItemId, TimeApprovalStatus.Submitted, 180), (approval.ItemId, approval.Status, approval.TotalMinutes));
        Assert.Equal(second.Approval.ApprovalRequestId, approval.ApprovalRequestId);
    }

    private static IApprovalService CommittingApprovals(IServiceProvider services)
    {
        var approvals = new Mock<IApprovalService>();

        approvals.Setup(service => service.RequestAsync(It.IsAny<ApprovalSubmission>(), It.IsAny<ClaimsPrincipal>(), It.IsAny<CancellationToken>()))
            .Returns(async (ApprovalSubmission submission, ClaimsPrincipal _, CancellationToken cancellationToken) =>
            {
                await services.GetRequiredService<ISession>().SaveChangesAsync(cancellationToken);

                return new ApprovalResult
                {
                    Request = new ApprovalRequest { ItemId = "req-" + Guid.NewGuid().ToString("N"), SubjectKind = submission.SubjectKind, SubjectId = submission.SubjectId, Status = ApprovalStatus.Pending },
                };
            });
        approvals.Setup(service => service.CancelAsync(It.IsAny<ApprovalRequest>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(async (ApprovalRequest _, string _, CancellationToken cancellationToken) =>
            {
                await services.GetRequiredService<ISession>().SaveChangesAsync(cancellationToken);

                return true;
            });

        return approvals.Object;
    }
}
