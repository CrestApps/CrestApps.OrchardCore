using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using CrestApps.OrchardCore.Expenses;
using CrestApps.OrchardCore.Expenses.Controllers;
using CrestApps.OrchardCore.Expenses.Models;
using CrestApps.OrchardCore.Expenses.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.DisplayManagement.Notify;

namespace CrestApps.OrchardCore.Tests.Expenses;

/// <summary>
/// A report waiting in Approvals is decided there, stage by stage: posting Approve or Reject on the report's own page
/// decides nothing, so nobody with Approve Expenses skips the stages left (review 4939673928).
/// </summary>
public sealed class ExpenseReportPendingApprovalTests
{
    private const string ReportId = "report-1";

    [Fact]
    public async Task Approve_WhileARequestIsPending_DecidesNothing()
    {
        // Arrange
        var reports = Reports();
        var notifier = new RecordingNotifier();
        var controller = Controller(reports.Object, notifier, pending: true);

        // Act
        var result = await controller.Approve(ReportId, []);

        // Assert
        Assert.IsType<RedirectToActionResult>(result);
        reports.Verify(service => service.ApproveAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()), Times.Never);
        Assert.Contains(notifier.Entries, entry => entry.Type == NotifyType.Warning);
    }

    [Fact]
    public async Task Reject_WhileARequestIsPending_DecidesNothing()
    {
        // Arrange
        var reports = Reports();
        var notifier = new RecordingNotifier();
        var controller = Controller(reports.Object, notifier, pending: true);

        // Act
        var result = await controller.Reject(ReportId, "Too much.");

        // Assert
        Assert.IsType<RedirectToActionResult>(result);
        reports.Verify(service => service.RejectAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        Assert.Contains(notifier.Entries, entry => entry.Type == NotifyType.Warning);
    }

    [Fact]
    public async Task Approve_WithNoRequestPending_DecidesOnThePage()
    {
        // Arrange
        var reports = Reports();
        var controller = Controller(reports.Object, new RecordingNotifier(), pending: false);

        // Act
        await controller.Approve(ReportId, []);

        // Assert
        reports.Verify(service => service.ApproveAsync(ReportId, "pat", It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    private static Mock<IExpenseReportService> Reports()
    {
        var reports = new Mock<IExpenseReportService>();
        reports
            .Setup(service => service.FindAsync(ReportId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExpenseReport { ItemId = ReportId, UserId = "someone-else", Status = ExpenseReportStatus.Submitted });
        reports
            .Setup(service => service.ApproveAsync(ReportId, It.IsAny<string>(), It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExpenseResult { Report = new ExpenseReport { ItemId = ReportId } });

        return reports;
    }

    private static ExpenseReportsController Controller(IExpenseReportService reports, RecordingNotifier notifier, bool pending)
    {
        var requests = new Mock<IApprovalRequestManager>();
        requests
            .Setup(manager => manager.FindPendingAsync(ExpensesConstants.ApprovalTypes.ExpenseReport, ReportId, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(pending ? new ApprovalRequest { ItemId = "request-1", Status = ApprovalStatus.Pending } : null);

        var controller = new ExpenseReportsController(
            reports,
            store: null,
            categories: null,
            access: null,
            attachments: null,
            records: null,
            contentManager: null,
            TestSecurity.Granting([ExpensesPermissions.ApproveExpenses]),
            notifier,
            new FixedOffsetLocalClock(() => DateTime.UtcNow, TimeSpan.Zero),
            [],
            new EchoHtmlLocalizer<ExpenseReportsController>(),
            RecipeRoundTrip.Localizer<ExpenseReportsController>());

        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = TestSecurity.User("pat"),
                RequestServices = new ServiceCollection().AddSingleton(requests.Object).BuildServiceProvider(),
            },
        };

        controller.Url = Mock.Of<Microsoft.AspNetCore.Mvc.IUrlHelper>();

        return controller;
    }
}
