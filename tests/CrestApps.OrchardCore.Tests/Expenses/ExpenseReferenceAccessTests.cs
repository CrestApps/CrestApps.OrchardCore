using System.Security.Claims;
using CrestApps.OrchardCore.Accounts.Services;
using CrestApps.OrchardCore.Attachments.Models;
using CrestApps.OrchardCore.Attachments.Services;
using CrestApps.OrchardCore.Expenses;
using CrestApps.OrchardCore.Expenses.Controllers;
using CrestApps.OrchardCore.Expenses.Core.Services;
using CrestApps.OrchardCore.Expenses.Models;
using CrestApps.OrchardCore.Expenses.Services;
using CrestApps.OrchardCore.Expenses.ViewModels;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Tests.Expenses;

/// <summary>
/// The customer, agreement and project an expense is charged to: only an account is a customer, only what the person may
/// view is taken, and a refused id leaves the form, so nothing names its record.
/// </summary>
public sealed class ExpenseReferenceAccessTests
{
    private const string AccountId = "account-1";
    private const string NoteId = "note-1";
    private const string HiddenAccountId = "account-hidden";
    private const string VisibleProjectId = "project-visible";
    private const string HiddenProjectId = "project-hidden";
    private const string Writer = "pat-id";

    [Theory]
    [InlineData(AccountId, true)]
    [InlineData(HiddenAccountId, false)]
    [InlineData(NoteId, false)]
    [InlineData("missing", false)]
    [InlineData(null, false)]
    public async Task Customer_IsAnAccountThePersonMayView(string id, bool expected)
        => Assert.Equal(expected, await References().CanViewAccountAsync(TestSecurity.User("pat"), id));

    [Fact]
    public async Task Customer_WithoutAccounts_IsNeverTaken()
        => Assert.False(await References(accounts: false).CanViewAccountAsync(TestSecurity.User("pat"), AccountId));

    [Fact]
    public async Task Names_AreOnlyGivenToAccounts()
    {
        // Act
        var names = await References().GetAccountNamesAsync([AccountId, NoteId]);

        // Assert
        Assert.Equal("Contoso", Assert.Single(names).Value);
    }

    [Theory]
    [InlineData("Project", VisibleProjectId, true)]
    [InlineData("Project", HiddenProjectId, false)]
    [InlineData("Agreement", "agreement-1", false)]
    public async Task Record_IsTakenWhenItsSourceSaysThePersonMayViewIt(string kind, string id, bool expected)
        => Assert.Equal(expected, await References().CanViewRecordAsync(TestSecurity.User("pat"), kind, id, TestContext.Current.CancellationToken));

    [Fact]
    public async Task SaveItem_ChargedToWhatThePersonCantView_SavesNothing_AndForgetsTheIds()
    {
        // Arrange
        await using var harness = await ExpensesTestHarness.CreateAsync();
        var report = await harness.CreateReportAsync(Writer);
        var item = new ExpenseItemEditorViewModel { AccountId = NoteId, AgreementId = "agreement-1", ProjectId = HiddenProjectId };

        // Act
        var (result, controller, attachments) = await SaveAsync(harness, report.ItemId, item);

        // Assert
        var model = Assert.IsType<ExpenseReportViewModel>(Assert.IsType<ViewResult>(result).Model);
        Assert.Equal((null, null, null), (model.NewItem.AccountId, model.NewItem.AgreementId, model.NewItem.ProjectId));
        Assert.Empty(model.SubjectTitles);

        foreach (var field in new[] { "AccountId", "AgreementId", "ProjectId" })
        {
            var entry = controller.ModelState[$"NewItem.{field}"];

            Assert.Single(entry.Errors);
            Assert.Null(entry.AttemptedValue);
        }

        Assert.Empty((await harness.FindReportAsync(report.ItemId)).Items);
        attachments.Verify(service => service.AddAsync(It.IsAny<IReadOnlyList<AttachmentUpload>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task SaveItem_KeepingWhatItHolds_IsSaved()
    {
        // Arrange: an expense already charged to a project its writer no longer sees.
        await using var harness = await ExpensesTestHarness.CreateAsync();
        var category = await harness.AddCategoryAsync("Travel");
        var report = await harness.CreateReportAsync(Writer);
        Assert.True((await harness.AddItemAsync(report.ItemId, Writer, new ExpenseItem { Id = "taxi", Date = new DateOnly(2026, 11, 10), CategoryId = category.ItemId, Amount = 20m, Currency = "USD", ProjectId = HiddenProjectId })).Succeeded);

        // Act
        var (result, _, _) = await SaveAsync(harness, report.ItemId, new ExpenseItemEditorViewModel { Id = "taxi", Date = new DateOnly(2026, 11, 10), CategoryId = category.ItemId, Amount = 25m, Currency = "USD", ProjectId = HiddenProjectId, AccountId = AccountId });

        // Assert
        Assert.IsType<RedirectToActionResult>(result);

        var saved = Assert.Single((await harness.FindReportAsync(report.ItemId)).Items);
        Assert.Equal((25m, HiddenProjectId, AccountId), (saved.Amount, saved.ProjectId, saved.AccountId));
    }

    private static async Task<(IActionResult Result, ExpenseReportsController Controller, Mock<IAttachmentService> Attachments)> SaveAsync(ExpensesTestHarness harness, string reportId, ExpenseItemEditorViewModel item)
    {
        var access = new Mock<IExpenseAccessService>();
        access.Setup(service => service.CanEditAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<ExpenseReport>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var attachments = new Mock<IAttachmentService>();
        ExpenseReportsController controller = null;

        var result = await harness.InScopeAsync(services =>
        {
            controller = new ExpenseReportsController(
                services.GetRequiredService<IExpenseReportService>(),
                services.GetRequiredService<ExpenseReportStore>(),
                new ExpenseReportPageBuilder(
                    services.GetRequiredService<ExpenseCategoryStore>(),
                    access.Object,
                    attachments.Object,
                    Records(),
                    References(),
                    TestSecurity.Granting([ExpensesPermissions.SubmitExpenses]),
                    new FixedOffsetLocalClock(() => ExpensesTestHarness.Now, TimeSpan.Zero)),
                access.Object,
                attachments.Object,
                References(),
                TestSecurity.Granting([ExpensesPermissions.SubmitExpenses]),
                new RecordingNotifier(),
                new FixedOffsetLocalClock(() => ExpensesTestHarness.Now, TimeSpan.Zero),
                new EchoHtmlLocalizer<ExpenseReportsController>(),
                RecipeRoundTrip.Localizer<ExpenseReportsController>())
            {
                ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = TestSecurity.User("pat"), RequestServices = services } },
                TempData = Mock.Of<ITempDataDictionary>(),
                Url = Mock.Of<IUrlHelper>(),
            };

            return controller.SaveItem(reportId, item);
        });

        return (result, controller, attachments);
    }

    private static ExpenseReferenceAccess References(bool accounts = true)
    {
        ContentItem[] items =
        [
            new() { ContentItemId = AccountId, ContentType = "Account", DisplayText = "Contoso" },
            new() { ContentItemId = HiddenAccountId, ContentType = "Account", DisplayText = "Fabrikam" },
            new() { ContentItemId = NoteId, ContentType = "InternalNote", DisplayText = "Merger" },
        ];

        var contentManager = new Mock<IContentManager>();
        contentManager
            .Setup(manager => manager.GetAsync(It.IsAny<string>(), It.IsAny<VersionOptions>()))
            .ReturnsAsync((string id, VersionOptions _) => items.FirstOrDefault(item => item.ContentItemId == id));
        contentManager
            .Setup(manager => manager.GetAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<VersionOptions>()))
            .ReturnsAsync((IEnumerable<string> ids, VersionOptions _) => items.Where(item => ids.Contains(item.ContentItemId)).ToList());

        var types = new Mock<IAccountContentTypeProvider>();
        types.Setup(provider => provider.IsAccountTypeAsync("Account")).ReturnsAsync(true);

        // Every content item may be viewed but the hidden account, so the note is refused for its type alone.
        var authorization = new Mock<IAuthorizationService>();
        authorization
            .Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ReturnsAsync((ClaimsPrincipal _, object resource, IEnumerable<IAuthorizationRequirement> _) => resource is ContentItem { ContentItemId: not HiddenAccountId } ? AuthorizationResult.Success() : AuthorizationResult.Failed());

        return new ExpenseReferenceAccess(Records(), contentManager.Object, authorization.Object, accounts ? [types.Object] : []);
    }

    // Projects have a source; agreements have none, as with Agreements off.
    private static IRecordDirectory Records()
    {
        var projects = new Mock<IRecordSource>();
        projects.Setup(source => source.CanViewAsync(It.IsAny<ClaimsPrincipal>(), VisibleProjectId, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var records = new Mock<IRecordDirectory>();
        records.Setup(directory => directory.GetSource("Project")).Returns(projects.Object);
        records
            .Setup(directory => directory.GetSummariesAsync(It.IsAny<IEnumerable<RecordRef>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<RecordRef, RecordSummary>());

        return records.Object;
    }
}
