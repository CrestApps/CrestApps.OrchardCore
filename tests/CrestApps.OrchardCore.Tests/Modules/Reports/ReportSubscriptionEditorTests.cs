using System.Security.Claims;
using CrestApps.OrchardCore.Reports;
using CrestApps.OrchardCore.Reports.Controllers;
using CrestApps.OrchardCore.Reports.Designer.Services;
using CrestApps.OrchardCore.Reports.Models;
using CrestApps.OrchardCore.Reports.Services;
using CrestApps.OrchardCore.Reports.Subscriptions;
using CrestApps.OrchardCore.Reports.Subscriptions.Models;
using CrestApps.OrchardCore.Reports.Subscriptions.Services;
using CrestApps.OrchardCore.Reports.ViewModels;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Email;
using OrchardCore.Localization;
using OrchardCore.Modules;
using OrchardCore.Security;
using OrchardCore.Security.Permissions;
using OrchardCore.Settings;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Tests.Modules.Reports;

/// <summary>
/// The report subscription page checks and saves what was entered through <see cref="ReportSubscriptionEditor"/>. These
/// tests pin what the page did before the code moved there: a report the person can see, up to 50 valid addresses, an
/// hour and a day in range and a file format the person may export, each refused on its field in the page's order; a
/// subscription saved with the tidied values; and, on the page, a form that is already refused copies nothing onto the
/// stored subscription.
/// </summary>
public sealed class ReportSubscriptionEditorTests
{
    private static readonly Permission _viewPermission = new("ViewGuardedReport", LocalizationSource.Create<ReportSubscriptionEditorTests>("View guarded report"));
    private static readonly Permission _exportPermission = new("ExportGuardedReport", LocalizationSource.Create<ReportSubscriptionEditorTests>("Export guarded report"));

    private readonly Dictionary<string, string[]> _grants = new()
    {
        ["person"] = [_viewPermission.Name, _exportPermission.Name, ReportSubscriptionPermissions.ManageReportSubscriptions.Name],
        ["viewer"] = [_viewPermission.Name, ReportSubscriptionPermissions.ManageReportSubscriptions.Name],
        ["stranger"] = [ReportSubscriptionPermissions.ManageReportSubscriptions.Name],
    };

    /// <summary>
    /// A form with every problem is refused on each field, in the page's order, and the subscription is left as it was.
    /// </summary>
    [Fact]
    public async Task ApplyAsync_RefusesEachProblemOnItsField_InThePagesOrder_AndChangesNothing()
    {
        // Arrange
        var subscription = Stored();

        // Act
        var errors = await Editor().ApplyAsync(Principal("person"), new ReportSubscriptionInput
        {
            ReportName = "unknown",
            Recipients = "not-an-email",
            Hour = 24,
            AttachmentFormat = "xyz",
        }, subscription);

        // Assert
        Assert.Equal(
            [
                new ReportSubscriptionError("ReportName", "Choose a report."),
                new ReportSubscriptionError("Recipients", "Enter up to 50 email addresses, separated by commas."),
                new ReportSubscriptionError(string.Empty, "Choose an hour from 0 to 23, and a day of the month from 1 to 28."),
                new ReportSubscriptionError("AttachmentFormat", "Choose a file format, or none."),
            ],
            errors);
        Assert.Equal(("Weekly sales", "team@example.com", 7), (subscription.Name, subscription.Recipients, subscription.Hour));
    }

    /// <summary>
    /// A report the person can't see, or none, is refused.
    /// </summary>
    [Theory]
    [InlineData("stranger", "guarded")]
    [InlineData("person", null)]
    [InlineData("person", "")]
    public async Task ApplyAsync_ForAReportThePersonCannotSee_RefusesTheReport(string user, string reportName)
    {
        // Act
        var errors = await Editor().ApplyAsync(Principal(user), Input(reportName: reportName), Stored());

        // Assert
        Assert.Equal([new ReportSubscriptionError("ReportName", "Choose a report.")], errors);
    }

    /// <summary>
    /// No address, more than 50, or one that is not an email is refused.
    /// </summary>
    [Theory]
    [InlineData("")]
    [InlineData(" , ; ")]
    [InlineData("team@example.com, nope")]
    public async Task ApplyAsync_ForBadRecipients_RefusesThem(string recipients)
    {
        // Act
        var errors = await Editor().ApplyAsync(Principal("person"), Input(recipients: recipients), Stored());

        // Assert
        Assert.Equal([new ReportSubscriptionError("Recipients", "Enter up to 50 email addresses, separated by commas.")], errors);
    }

    /// <summary>
    /// Fifty addresses pass and fifty-one are refused.
    /// </summary>
    [Theory]
    [InlineData(50, true)]
    [InlineData(51, false)]
    public async Task ApplyAsync_AcceptsUpToFiftyRecipients(int count, bool accepted)
    {
        // Arrange
        var recipients = string.Join(", ", Enumerable.Range(1, count).Select(index => $"person{index}@example.com"));

        // Act
        var errors = await Editor().ApplyAsync(Principal("person"), Input(recipients: recipients), Stored());

        // Assert
        Assert.Equal(accepted, errors.Count == 0);
    }

    /// <summary>
    /// An hour outside 0 to 23 or a day outside 1 to 28 is refused for the whole form.
    /// </summary>
    [Theory]
    [InlineData(-1, 1)]
    [InlineData(24, 1)]
    [InlineData(7, 0)]
    [InlineData(7, 29)]
    public async Task ApplyAsync_ForAnHourOrDayOutOfRange_RefusesTheForm(int hour, int dayOfMonth)
    {
        // Arrange
        var input = Input();
        input.Hour = hour;
        input.DayOfMonth = dayOfMonth;

        // Act
        var errors = await Editor().ApplyAsync(Principal("person"), input, Stored());

        // Assert
        Assert.Equal([new ReportSubscriptionError(string.Empty, "Choose an hour from 0 to 23, and a day of the month from 1 to 28.")], errors);
    }

    /// <summary>
    /// A file format for a report the person may not export is refused on the format field.
    /// </summary>
    [Fact]
    public async Task ApplyAsync_AFileFormatWithoutTheExportPermission_IsRefused()
    {
        // Arrange
        var input = Input();
        input.AttachmentFormat = ReportsConstants.CsvExportFormat;

        // Act
        var errors = await Editor().ApplyAsync(Principal("viewer"), input, Stored());

        // Assert
        Assert.Equal([new ReportSubscriptionError("AttachmentFormat", "You may not export this report, so no file can be attached. Choose no file format.")], errors);
    }

    /// <summary>
    /// What was entered is saved tidied: the trimmed name, the addresses once each joined by commas, and no file format
    /// when none is picked.
    /// </summary>
    [Fact]
    public async Task ApplyAsync_SavesTheTidiedValues()
    {
        // Arrange
        var subscription = Stored();
        var input = new ReportSubscriptionInput
        {
            Name = "  Daily guard  ",
            ReportName = "guarded",
            Frequency = ReportSubscriptionFrequency.Monthly,
            DayOfWeek = DayOfWeek.Friday,
            DayOfMonth = 28,
            Hour = 0,
            Recipients = "a@example.com; A@example.com\nb@example.com,",
            AttachmentFormat = "  ",
            IsEnabled = false,
        };

        // Act
        var errors = await Editor().ApplyAsync(Principal("person"), input, subscription);

        // Assert
        Assert.Empty(errors);
        Assert.Equal(("Daily guard", "guarded", ReportSubscriptionFrequency.Monthly, DayOfWeek.Friday, 28, 0), (subscription.Name, subscription.ReportName, subscription.Frequency, subscription.DayOfWeek, subscription.DayOfMonth, subscription.Hour));
        Assert.Equal("a@example.com, b@example.com", subscription.Recipients);
        Assert.Null(subscription.AttachmentFormat);
        Assert.False(subscription.IsEnabled);
    }

    /// <summary>
    /// A subscription with no name is named after its report, and a file format the person may export is kept.
    /// </summary>
    [Fact]
    public async Task ApplyAsync_WithoutAName_NamesTheSubscriptionAfterTheReport()
    {
        // Arrange
        var subscription = Stored();
        var input = Input();
        input.Name = " ";
        input.AttachmentFormat = ReportsConstants.CsvExportFormat;

        // Act
        var errors = await Editor().ApplyAsync(Principal("person"), input, subscription);

        // Assert
        Assert.Empty(errors);
        Assert.Equal("Guarded", subscription.Name);
        Assert.Equal(ReportsConstants.CsvExportFormat, subscription.AttachmentFormat);
    }

    /// <summary>
    /// With no subscription the input is only checked.
    /// </summary>
    [Fact]
    public async Task ApplyAsync_WithoutASubscription_OnlyChecks()
    {
        // Act
        var refused = await Editor().ApplyAsync(Principal("person"), Input(recipients: "nope"), subscription: null);
        var accepted = await Editor().ApplyAsync(Principal("person"), Input(), subscription: null);

        // Assert
        Assert.Single(refused);
        Assert.Empty(accepted);
    }

    /// <summary>
    /// On the page, a form that is already refused (a field that did not bind) still shows the editor's own errors, but
    /// copies nothing onto the stored subscription and saves nothing, as the page did on main.
    /// </summary>
    [Fact]
    public async Task EditPost_WhenTheFormIsAlreadyRefused_CopiesNothingOntoTheSubscription()
    {
        // Arrange
        var subscription = Stored();
        var store = Store(subscription);
        var controller = Controller(store.Object);
        controller.ModelState.AddModelError(nameof(ReportSubscriptionEditViewModel.DayOfMonth), "The value 'x' is not valid.");

        // Act
        var result = await controller.EditPost("subscription-1", new ReportSubscriptionEditViewModel { Name = "Changed", ReportName = "guarded", Recipients = "new@example.com" }, submit: null);

        // Assert
        Assert.IsType<ViewResult>(result);
        Assert.Equal(("Weekly sales", "team@example.com"), (subscription.Name, subscription.Recipients));
        store.Verify(value => value.UpdateAsync(It.IsAny<ReportSubscription>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// On the page, a form that is already refused also shows the editor's own errors with it.
    /// </summary>
    [Fact]
    public async Task EditPost_WhenTheFormIsAlreadyRefused_StillShowsTheEditorsErrors()
    {
        // Arrange
        var controller = Controller(Store(Stored()).Object);
        controller.ModelState.AddModelError(nameof(ReportSubscriptionEditViewModel.DayOfMonth), "The value 'x' is not valid.");

        // Act
        await controller.EditPost("subscription-1", new ReportSubscriptionEditViewModel { ReportName = "guarded", Recipients = "nope" }, submit: null);

        // Assert
        Assert.True(controller.ModelState.ContainsKey(nameof(ReportSubscriptionEditViewModel.Recipients)));
    }

    /// <summary>
    /// On the page, a valid form is copied onto the subscription and saved.
    /// </summary>
    [Fact]
    public async Task EditPost_WhenTheFormIsValid_SavesTheSubscription()
    {
        // Arrange
        var subscription = Stored();
        var store = Store(subscription);
        var controller = Controller(store.Object);

        // Act
        var result = await controller.EditPost("subscription-1", new ReportSubscriptionEditViewModel { Name = "Changed", ReportName = "guarded", Recipients = "new@example.com" }, submit: null);

        // Assert
        Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(("Changed", "new@example.com"), (subscription.Name, subscription.Recipients));
        store.Verify(value => value.UpdateAsync(subscription, It.IsAny<CancellationToken>()), Times.Once);
    }

    private ReportSubscriptionEditor Editor()
        => new(ReportManager().Object, ExportManager(), new SourceTextLocalizerFactory(), Authorization(), new PassThroughStringLocalizer<ReportSubscriptionEditor>());

    private ReportSubscriptionsController Controller(IReportSubscriptionStore store)
    {
        var site = new Mock<ISite>();
        var siteService = new Mock<ISiteService>();
        siteService.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(site.Object);

        var clock = new Mock<IClock>();
        clock.SetupGet(value => value.UtcNow).Returns(new DateTime(2026, 11, 20, 9, 0, 0, DateTimeKind.Utc));

        var service = new ReportSubscriptionService(
            store,
            ReportManager().Object,
            ExportManager(),
            new ReportDisplayValueResolver(Mock.Of<IShapeFactory>(), Mock.Of<IDisplayHelper>()),
            new SourceTextLocalizerFactory(),
            siteService.Object,
            clock.Object,
            Authorization(),
            new ReportOwnerPrincipalResolver(
                new Mock<UserManager<IUser>>(Mock.Of<IUserStore<IUser>>(), null, null, null, null, null, null, null, null).Object,
                Mock.Of<IUserClaimsPrincipalFactory<IUser>>()),
            NullLogger<ReportSubscriptionService>.Instance,
            new PassThroughStringLocalizer<ReportSubscriptionService>(),
            Mock.Of<IEmailService>());

        return new ReportSubscriptionsController(
            store,
            service,
            Editor(),
            ReportManager().Object,
            ExportManager(),
            new SourceTextLocalizerFactory(),
            Authorization(),
            new RecordingNotifier(),
            clock.Object,
            Mock.Of<IDisplayManager<ReportSubscriptionEditViewModel>>(),
            Mock.Of<IUpdateModelAccessor>(),
            new EchoHtmlLocalizer<ReportSubscriptionsController>())
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = Principal("person") },
            },
        };
    }

    private static Mock<IReportSubscriptionStore> Store(ReportSubscription subscription)
    {
        var store = new Mock<IReportSubscriptionStore>();
        store.Setup(value => value.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string id, CancellationToken _) => ValueTask.FromResult(id == subscription.ItemId ? subscription : null));

        return store;
    }

    private static ReportSubscription Stored()
        => new()
        {
            ItemId = "subscription-1",
            Name = "Weekly sales",
            ReportName = "guarded",
            Recipients = "team@example.com",
            Frequency = ReportSubscriptionFrequency.Weekly,
            Hour = 7,
        };

    private static ReportSubscriptionInput Input(string reportName = "guarded", string recipients = "team@example.com")
        => new() { Name = "Guard", ReportName = reportName, Recipients = recipients };

    private static Mock<IReportManager> ReportManager()
    {
        var descriptor = new ReportDescriptor(
            "guarded",
            LocalizationSource.Create<ReportSubscriptionEditorTests>("Guarded"),
            LocalizationSource.Create<ReportSubscriptionEditorTests>("A report with an export permission."),
            ReportsConstants.Categories.General,
            _viewPermission,
            typeof(IReportRunner),
            _ => Mock.Of<IReportRunner>())
        {
            ExportPermission = _exportPermission,
        };

        var reportManager = new Mock<IReportManager>();
        reportManager.Setup(manager => manager.GetReports()).Returns([descriptor]);
        reportManager.Setup(manager => manager.GetDescriptor("guarded")).Returns(descriptor);

        return reportManager;
    }

    // The CSV format, as the Reports feature registers it.
    private static ReportExportManager ExportManager()
    {
        var services = new ServiceCollection().AddReportExportFormat<CsvReportExportFormat>().BuildServiceProvider();

        return new ReportExportManager(services.GetRequiredService<IOptions<ReportExportFormatOptions>>(), services);
    }

    private static ClaimsPrincipal Principal(string userName)
        => new(new ClaimsIdentity([new Claim(ClaimTypes.Name, userName)], "Test"));

    // Grants each user, by name, the permissions listed for them.
    private IAuthorizationService Authorization()
    {
        var authorizationService = new Mock<IAuthorizationService>();

        authorizationService
            .Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ReturnsAsync((ClaimsPrincipal user, object _, IEnumerable<IAuthorizationRequirement> requirements) =>
                _grants.TryGetValue(user.Identity?.Name ?? string.Empty, out var granted) &&
                requirements.OfType<PermissionRequirement>().All(requirement => granted.Contains(requirement.Permission.Name))
                    ? AuthorizationResult.Success()
                    : AuthorizationResult.Failed());

        return authorizationService.Object;
    }
}
