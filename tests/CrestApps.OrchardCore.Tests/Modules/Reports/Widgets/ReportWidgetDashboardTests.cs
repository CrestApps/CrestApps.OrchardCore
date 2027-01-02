using System.Security.Claims;
using CrestApps.OrchardCore.Reports;
using CrestApps.OrchardCore.Reports.Services;
using CrestApps.OrchardCore.Reports.Widgets.Models;
using CrestApps.OrchardCore.Reports.Widgets.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.Contents;
using OrchardCore.Localization;
using OrchardCore.Security;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tests.Modules.Reports.Widgets;

/// <summary>
/// The admin dashboard shows a person who doesn't manage it the widgets they may view; a report widget is one they may
/// run and whose audience they are in (WP15-T02).
/// </summary>
public sealed class ReportWidgetDashboardTests
{
    private static readonly Permission _viewServiceReports = new("ViewServiceReports");
    private static readonly Permission _viewFinanceReports = new("ViewFinanceReports");

    [Fact]
    public async Task Dashboard_HidesWidgetsUserCannotRun()
    {
        // Arrange
        var agent = CalendarTestHarness.User("agent", _viewServiceReports.Name, "role:Service Desk Agent");
        var service = Widget("service-widget", "service-report");
        var finance = Widget("finance-widget", "finance-report");

        // Act
        var seesService = await CanSeeAsync(agent, service);
        var seesFinance = await CanSeeAsync(agent, finance);

        // Assert
        Assert.True(seesService);
        Assert.False(seesFinance);
    }

    [Fact]
    public async Task Dashboard_HidesWidgetsOfOtherRoles()
    {
        // Arrange
        var agent = CalendarTestHarness.User("agent", _viewServiceReports.Name, _viewFinanceReports.Name, "role:Service Desk Agent");
        var forAgents = Widget("agents-widget", "service-report", "Service Desk Agent");
        var forFinance = Widget("finance-widget", "service-report", "Finance");

        // Act
        var seesAgents = await CanSeeAsync(agent, forAgents);
        var seesFinance = await CanSeeAsync(agent, forFinance);

        // Assert
        Assert.True(seesAgents);
        Assert.False(seesFinance);
    }

    [Fact]
    public async Task Dashboard_HidesAWidgetWithNoReport()
    {
        // Arrange
        var agent = CalendarTestHarness.User("agent", _viewServiceReports.Name);

        // Act
        var sees = await CanSeeAsync(agent, Widget("empty-widget", null));

        // Assert
        Assert.False(sees);
    }

    [Fact]
    public async Task OtherContent_IsLeftToItsOwnRules()
    {
        // Arrange
        var agent = CalendarTestHarness.User("agent");
        var article = new ContentItem { ContentItemId = "article", ContentType = "Article" };

        // Act
        var context = await HandleAsync(agent, article);

        // Assert
        Assert.False(context.HasSucceeded);
        Assert.False(context.HasFailed);
    }

    private static ContentItem Widget(string id, string reportName, params string[] roles)
    {
        var item = new ContentItem { ContentItemId = id, ContentType = ReportWidgetConstants.GenericWidgetType };

        item.Weld<ReportWidgetPart>();
        item.Alter<ReportWidgetPart>(part =>
        {
            part.ReportName = reportName;
            part.Roles = roles;
        });

        return item;
    }

    private static async Task<bool> CanSeeAsync(ClaimsPrincipal user, ContentItem widget)
    {
        var context = await HandleAsync(user, widget);

        return context.HasSucceeded && !context.HasFailed;
    }

    private static async Task<AuthorizationHandlerContext> HandleAsync(ClaimsPrincipal user, ContentItem resource)
    {
        var reports = new Mock<IReportManager>();

        reports.Setup(value => value.GetDescriptor("service-report")).Returns(Descriptor("service-report", _viewServiceReports));
        reports.Setup(value => value.GetDescriptor("finance-report")).Returns(Descriptor("finance-report", _viewFinanceReports));

        var definitions = new Mock<IContentDefinitionManager>();

        definitions.Setup(value => value.GetTypeDefinitionAsync(It.IsAny<string>())).ReturnsAsync((ContentTypeDefinition)null);

        var authorization = new Mock<IAuthorizationService>();

        authorization.Setup(value => value.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ReturnsAsync((ClaimsPrincipal principal, object _, IEnumerable<IAuthorizationRequirement> requirements) =>
                requirements.OfType<PermissionRequirement>().All(requirement => principal.HasClaim(Permission.ClaimType, requirement.Permission.Name))
                    ? AuthorizationResult.Success()
                    : AuthorizationResult.Failed());

        var services = new ServiceCollection()
            .AddSingleton(reports.Object)
            .AddSingleton(definitions.Object)
            .AddSingleton(authorization.Object)
            .BuildServiceProvider();

        var requirement = new PermissionRequirement(CommonPermissions.ViewContent);
        var context = new AuthorizationHandlerContext([requirement], user, resource);

        await new ReportWidgetAuthorizationHandler(services).HandleAsync(context);

        return context;
    }

    private static ReportDescriptor Descriptor(string name, Permission permission)
        => new(name, LocalizationSource.Create<ReportWidgetDashboardTests>("Report"), null, "Professional services", permission, typeof(ReportWidgetDashboardTests), _ => null);
}
