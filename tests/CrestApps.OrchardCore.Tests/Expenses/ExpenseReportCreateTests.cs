using CrestApps.OrchardCore.Expenses;
using CrestApps.OrchardCore.Expenses.Controllers;
using CrestApps.OrchardCore.Expenses.Models;
using CrestApps.OrchardCore.Expenses.Services;
using CrestApps.OrchardCore.Expenses.ViewModels;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;

namespace CrestApps.OrchardCore.Tests.Expenses;

/// <summary>
/// New Expense Report opens a form: nothing is kept, and no number is taken, until it is saved with a title, so
/// abandoned reports don't pile up as numbered drafts.
/// </summary>
public sealed class ExpenseReportCreateTests
{
    private static readonly DateTime _now = new(2026, 12, 15, 17, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task OpeningTheForm_KeepsNothing()
    {
        // Arrange
        var reports = new Mock<IExpenseReportService>(MockBehavior.Strict);
        var controller = Controller(reports.Object);

        // Act
        var result = await controller.Create();

        // Assert
        var view = Assert.IsType<ViewResult>(result);
        var model = Assert.IsType<NewExpenseReportViewModel>(view.Model);
        Assert.False(string.IsNullOrWhiteSpace(model.Title));
        reports.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task SavingWithoutATitle_KeepsNothing_AndAsksForOne()
    {
        // Arrange
        var reports = new Mock<IExpenseReportService>(MockBehavior.Strict);
        var controller = Controller(reports.Object);

        // Act
        var result = await controller.CreatePost(new NewExpenseReportViewModel { Title = "  " });

        // Assert
        Assert.IsType<ViewResult>(result);
        Assert.True(controller.ModelState.ContainsKey(nameof(NewExpenseReportViewModel.Title)));
        reports.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Saving_CreatesTheReport_AndOpensIt()
    {
        // Arrange
        var reports = new Mock<IExpenseReportService>();
        reports
            .Setup(service => service.CreateAsync("pat-id", "pat", "Customer visit", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExpenseResult { Report = new ExpenseReport { ItemId = "report-1" } });
        var controller = Controller(reports.Object);

        // Act
        var result = await controller.CreatePost(new NewExpenseReportViewModel { Title = "Customer visit" });

        // Assert
        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(ExpenseReportsController.Report), redirect.ActionName);
        Assert.Equal("report-1", redirect.RouteValues["id"]);
        reports.Verify(service => service.CreateAsync("pat-id", "pat", "Customer visit", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task SomeoneWhoMayNotSubmitExpenses_IsRefusedTheForm()
    {
        // Arrange
        var reports = new Mock<IExpenseReportService>(MockBehavior.Strict);
        var controller = Controller(reports.Object, grants: []);

        // Act & Assert
        Assert.IsType<ForbidResult>(await controller.Create());
        Assert.IsType<ForbidResult>(await controller.CreatePost(new NewExpenseReportViewModel { Title = "Trip" }));
        reports.VerifyNoOtherCalls();
    }

    private static ExpenseReportsController Controller(IExpenseReportService reports, global::OrchardCore.Security.Permissions.Permission[] grants = null)
    {
        var controller = new ExpenseReportsController(
            reports,
            store: null,
            categories: null,
            access: null,
            attachments: null,
            records: null,
            contentManager: null,
            TestSecurity.Granting(grants ?? [ExpensesPermissions.SubmitExpenses]),
            new RecordingNotifier(),
            new FixedOffsetLocalClock(() => _now, TimeSpan.FromHours(-8)),
            [],
            new EchoHtmlLocalizer<ExpenseReportsController>(),
            RecipeRoundTrip.Localizer<ExpenseReportsController>());

        controller.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = TestSecurity.User("pat") } };

        return controller;
    }
}
