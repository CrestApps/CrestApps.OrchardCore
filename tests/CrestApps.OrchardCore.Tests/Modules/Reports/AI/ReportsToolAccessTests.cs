using System.Text.Json;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Security;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Reports;
using CrestApps.OrchardCore.Reports.AI;
using CrestApps.OrchardCore.Reports.AI.Access;
using CrestApps.OrchardCore.Reports.Designer;
using CrestApps.OrchardCore.Reports.Designer.Models;
using CrestApps.OrchardCore.Reports.Designer.Services;
using CrestApps.OrchardCore.Reports.Services;
using CrestApps.OrchardCore.Reports.Subscriptions;
using CrestApps.OrchardCore.Reports.Subscriptions.Models;
using CrestApps.OrchardCore.Reports.Subscriptions.Services;
using CrestApps.OrchardCore.Tests.AI.Access;
using CrestApps.OrchardCore.Tests.Modules.Reports.Designer.Module;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;
using AgentToolTestContext = CrestApps.OrchardCore.Tests.Agent.AgentToolTestContext;

namespace CrestApps.OrchardCore.Tests.Modules.Reports.AI;

/// <summary>
/// Who may call the report tools: a built-in report asks for its own permission, a designed report and a view are checked
/// on the record with the authorization handler of the Report Builder, and a subscription asks for the permissions of the
/// report it emails.
/// </summary>
public sealed class ReportsToolAccessTests : IAsyncLifetime
{
    private const string OwnReport = "own-report";
    private const string OthersReport = "others-report";
    private const string OwnView = "own-view";
    private const string OthersView = "others-view";

    private static readonly string _build = ReportDesignerPermissions.ManageOwnReportDesigns.Name;
    private static readonly string _manageAll = ReportDesignerPermissions.ManageAllReportDesigns.Name;
    private static readonly string _viewAll = ReportDesignerPermissions.ViewAllReportDesigns.Name;
    private static readonly string _sharePublicly = ReportDesignerPermissions.ShareReportsPublicly.Name;
    private static readonly string _manageSubscriptions = ReportSubscriptionPermissions.ManageReportSubscriptions.Name;
    private static readonly string _viewSales = SalesTestReport.Permission.Name;
    private static readonly string _exportSales = SalesTestReport.ExportPermission.Name;

    private ReportToolHarness _harness;

    public async ValueTask InitializeAsync()
    {
        _harness = await ReportToolHarness.CreateAsync();

        await _harness.Designs.CreateAsync(ReportToolHarness.Report(OwnReport, "My report", ReportToolHarness.CallerId), TestContext.Current.CancellationToken);
        await _harness.Designs.CreateAsync(ReportToolHarness.Report(OthersReport, "Somebody else's report"), TestContext.Current.CancellationToken);
        await _harness.Views.CreateAsync(View(OwnView, ReportToolHarness.CallerId), TestContext.Current.CancellationToken);
        await _harness.Views.CreateAsync(View(OthersView, ReportToolHarness.OwnerId), TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync()
        => await _harness.DisposeAsync();

    [Theory]
    [InlineData(null, null)]
    [InlineData("ExportSalesTestReport", null)]
    [InlineData("ViewSalesTestReport", "sales-test-report|own")]
    [InlineData("ViewAllReportDesigns", "own|others")]
    public async Task ListingReports_ShowsTheOnesTheCallerMayOpen(string permission, string expected)
    {
        // Arrange
        string[] granted = permission is null ? [] : [permission];

        // Act
        var decision = await DecideAsync(ListReportsTool.TheName, new(), granted);

        // Assert
        Assert.Equal(expected is not null, decision.IsAllowed);

        if (expected is null)
        {
            return;
        }

        var ids = expected.Split('|').Select(id => id switch { "own" => OwnReport, "others" => OthersReport, _ => SalesTestReport.Name });

        Assert.Equal(ids.Order(StringComparer.Ordinal), Assert.IsType<OpenableReports>(decision.Record).Ids.Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData(GetReportTool.TheName)]
    [InlineData(RunReportTool.TheName)]
    public async Task ABuiltInReport_NeedsItsOwnPermission(string toolName)
    {
        // Arrange
        var arguments = Id(SalesTestReport.Name);

        // Act & Assert
        Assert.True((await DecideAsync(toolName, arguments, _viewSales)).IsAllowed);
        Assert.False((await DecideAsync(toolName, arguments, _viewAll, _manageAll)).IsAllowed);
    }

    [Fact]
    public async Task ExportingABuiltInReport_NeedsItsExportPermissionToo()
    {
        // Arrange
        var arguments = Id(SalesTestReport.Name);

        // Act & Assert
        Assert.True((await DecideAsync(ExportReportTool.TheName, arguments, _viewSales, _exportSales)).IsAllowed);
        Assert.False((await DecideAsync(ExportReportTool.TheName, arguments, _viewSales)).IsAllowed);
        Assert.False((await DecideAsync(ExportReportTool.TheName, arguments, _exportSales)).IsAllowed);
    }

    [Theory]
    [InlineData(GetReportTool.TheName)]
    [InlineData(RunReportTool.TheName)]
    [InlineData(ExportReportTool.TheName)]
    public async Task ADesignedReport_IsForItsOwner_ThePeopleItIsSharedWith_AndWhoeverMayViewAll(string toolName)
    {
        // Arrange
        var shared = ReportToolHarness.Report("shared-report");
        shared.SharedUserNames = [ReportToolHarness.CallerName];
        await _harness.Designs.CreateAsync(shared, TestContext.Current.CancellationToken);

        // Act & Assert
        Assert.True((await DecideAsync(toolName, Id(OwnReport))).IsAllowed);
        Assert.True((await DecideAsync(toolName, Id("shared-report"))).IsAllowed);
        Assert.True((await DecideAsync(toolName, Id(OthersReport), _viewAll)).IsAllowed);
        Assert.False((await DecideAsync(toolName, Id(OthersReport), _build, _viewSales)).IsAllowed);
    }

    [Theory]
    [InlineData(GetReportTool.TheName)]
    [InlineData(RunReportTool.TheName)]
    [InlineData(ExportReportTool.TheName)]
    [InlineData(SaveReportDesignTool.TheName)]
    [InlineData(RestoreReportDesignVersionTool.TheName)]
    [InlineData(DeleteReportDesignTool.TheName)]
    [InlineData(ShareReportDesignTool.TheName)]
    [InlineData(SetReportShareLinkTool.TheName)]
    [InlineData(ListReportViewsTool.TheName)]
    [InlineData(SaveReportViewTool.TheName)]
    [InlineData(DeleteReportViewTool.TheName)]
    public async Task TheRefusal_IsTheSame_ForARecordThatDoesNotExistAndOneTheCallerMayNotUse(string toolName)
    {
        // Arrange
        var isView = toolName is ListReportViewsTool.TheName or SaveReportViewTool.TheName or DeleteReportViewTool.TheName;
        var othersRecord = isView ? OthersView : OthersReport;

        // Act
        var notAllowed = await DecideAsync(toolName, Id(othersRecord), _build);
        var missing = await DecideAsync(toolName, Id("nothing"), _manageAll, _viewAll, _sharePublicly);

        // Assert
        Assert.False(notAllowed.IsAllowed);
        Assert.False(missing.IsAllowed);
        Assert.Equal(notAllowed.Reason.Replace(othersRecord, "nothing", StringComparison.Ordinal), missing.Reason);
    }

    [Theory]
    [InlineData("definition")]
    [InlineData("Versions")]
    [InlineData("[\"definition\", \"versions\"]")]
    public async Task ReadingTheDefinitionOrTheVersions_NeedsToChangeTheReport(string include)
    {
        // Arrange
        var arguments = Id(OwnReport);
        arguments["include"] = include;

        // Act & Assert: owning the report is enough to view it, but not to change it.
        Assert.False((await DecideAsync(GetReportTool.TheName, arguments)).IsAllowed);
        Assert.True((await DecideAsync(GetReportTool.TheName, arguments, _build)).IsAllowed);
    }

    [Fact]
    public async Task ReadingTheShareLinks_NeedsToShareReportsPubliclyToo()
    {
        // Arrange
        var arguments = Id(OwnReport);
        arguments["include"] = JsonSerializer.SerializeToElement(new[] { "shareLinks" });

        // Act & Assert
        Assert.False((await DecideAsync(GetReportTool.TheName, arguments, _build)).IsAllowed);
        Assert.True((await DecideAsync(GetReportTool.TheName, arguments, _build, _sharePublicly)).IsAllowed);
    }

    [Fact]
    public async Task AnUnknownPart_AsksForNothingMore()
    {
        // Arrange
        var arguments = Id(OwnReport);
        arguments["include"] = new[] { "owner" };

        // Act & Assert
        Assert.True((await DecideAsync(GetReportTool.TheName, arguments)).IsAllowed);
    }

    [Fact]
    public async Task ExportingADesignedReportThatAllowsNoExport_NeedsToChangeIt()
    {
        // Arrange
        var report = ReportToolHarness.Report(OwnReport, "My report", ReportToolHarness.CallerId);
        report.AllowExport = false;
        await _harness.Designs.UpdateAsync(report, TestContext.Current.CancellationToken);

        // Act & Assert
        Assert.False((await DecideAsync(ExportReportTool.TheName, Id(OwnReport))).IsAllowed);
        Assert.True((await DecideAsync(ExportReportTool.TheName, Id(OwnReport), _build)).IsAllowed);
        Assert.True((await DecideAsync(RunReportTool.TheName, Id(OwnReport))).IsAllowed);
    }

    [Theory]
    [InlineData(SaveReportDesignTool.TheName)]
    [InlineData(RestoreReportDesignVersionTool.TheName)]
    [InlineData(DeleteReportDesignTool.TheName)]
    [InlineData(ShareReportDesignTool.TheName)]
    public async Task ChangingADesignedReport_IsForItsOwnerWhoBuildsReports_AndWhoeverManagesAll(string toolName)
    {
        // Act & Assert
        Assert.True((await DecideAsync(toolName, Id(OwnReport), _build)).IsAllowed);
        Assert.True((await DecideAsync(toolName, Id(OthersReport), _manageAll)).IsAllowed);
        Assert.False((await DecideAsync(toolName, Id(OwnReport))).IsAllowed);
        Assert.False((await DecideAsync(toolName, Id(OthersReport), _build, _viewAll, _sharePublicly)).IsAllowed);
    }

    [Theory]
    [InlineData(SaveReportDesignTool.TheName)]
    [InlineData(SaveReportViewTool.TheName)]
    [InlineData(ListReportViewsTool.TheName)]
    public async Task ACallThatNamesNoRecord_NeedsToBuildReports(string toolName)
    {
        // Act & Assert
        Assert.True((await DecideAsync(toolName, [], _build)).IsAllowed);
        Assert.False((await DecideAsync(toolName, [], _viewAll)).IsAllowed);
    }

    [Fact]
    public async Task DeletingAReportThatWasNeverPublished_IsForItsOwner()
    {
        // Arrange
        var history = _harness.Build().GetRequiredService<ReportDesignHistoryService>();
        var own = await history.CreateDraftAsync(ReportToolHarness.Report(), ReportDesignerPrincipals.User(ReportToolHarness.CallerId, ReportToolHarness.CallerName));
        var others = await history.CreateDraftAsync(ReportToolHarness.Report(), ReportDesignerPrincipals.User("bob", "Bob"));

        // Act & Assert
        Assert.True((await DecideAsync(DeleteReportDesignTool.TheName, Id(own.DesignId), _build)).IsAllowed);
        Assert.False((await DecideAsync(DeleteReportDesignTool.TheName, Id(others.DesignId), _build)).IsAllowed);
    }

    [Fact]
    public async Task SharingWithVisitors_NeedsToShareReportsPubliclyToo_UnlessTheReportIsPublicAlready()
    {
        // Arrange
        var visitors = Id(OwnReport);
        visitors["roles"] = new[] { "Sales Manager", "anonymous" };
        var colleagues = Id(OwnReport);
        colleagues["roles"] = new[] { "Sales Manager" };

        // Act & Assert
        Assert.True((await DecideAsync(ShareReportDesignTool.TheName, colleagues, _build)).IsAllowed);
        Assert.False((await DecideAsync(ShareReportDesignTool.TheName, visitors, _build)).IsAllowed);
        Assert.True((await DecideAsync(ShareReportDesignTool.TheName, visitors, _build, _sharePublicly)).IsAllowed);

        var report = ReportToolHarness.Report(OwnReport, "My report", ReportToolHarness.CallerId);
        report.SharedRoles = ["Anonymous"];
        await _harness.Designs.UpdateAsync(report, TestContext.Current.CancellationToken);

        Assert.True((await DecideAsync(ShareReportDesignTool.TheName, visitors, _build)).IsAllowed);
    }

    [Fact]
    public async Task AShareLink_NeedsToChangeTheReport_AndToShareReportsPublicly()
    {
        // Act & Assert
        Assert.True((await DecideAsync(SetReportShareLinkTool.TheName, Id(OwnReport), _build, _sharePublicly)).IsAllowed);
        Assert.False((await DecideAsync(SetReportShareLinkTool.TheName, Id(OwnReport), _build)).IsAllowed);
        Assert.False((await DecideAsync(SetReportShareLinkTool.TheName, Id(OthersReport), _build, _sharePublicly)).IsAllowed);
    }

    [Theory]
    [InlineData(ListReportViewsTool.TheName)]
    [InlineData(SaveReportViewTool.TheName)]
    [InlineData(DeleteReportViewTool.TheName)]
    public async Task AReportView_IsForItsOwnerWhoBuildsReports_AndWhoeverManagesAll(string toolName)
    {
        // Act & Assert
        Assert.True((await DecideAsync(toolName, Id(OwnView), _build)).IsAllowed);
        Assert.True((await DecideAsync(toolName, Id(OthersView), _manageAll)).IsAllowed);
        Assert.False((await DecideAsync(toolName, Id(OwnView))).IsAllowed);
        Assert.False((await DecideAsync(toolName, Id(OthersView), _build)).IsAllowed);
    }

    [Theory]
    [InlineData(GetReportTool.TheName)]
    [InlineData(RunReportTool.TheName)]
    [InlineData(ExportReportTool.TheName)]
    [InlineData(SaveReportDesignTool.TheName)]
    [InlineData(RestoreReportDesignVersionTool.TheName)]
    [InlineData(DeleteReportDesignTool.TheName)]
    [InlineData(ShareReportDesignTool.TheName)]
    [InlineData(SetReportShareLinkTool.TheName)]
    [InlineData(ListReportViewsTool.TheName)]
    [InlineData(SaveReportViewTool.TheName)]
    [InlineData(DeleteReportViewTool.TheName)]
    public async Task ARecordSavedEarlierInTheSameMessage_IsLeftToTheTool_WhichSaysSo(string toolName)
    {
        // Arrange: the record can't be read yet.
        var services = _harness.Build(true, _build);
        var before = await AIToolAccessTestServices.DecideAsync(toolName, new CallServices(services), Id("just-saved"));
        services.GetRequiredService<ReportToolScopeChanges>().Record("just-saved");

        // Act
        var after = await AIToolAccessTestServices.DecideAsync(toolName, new CallServices(services), Id("just-saved"));

        // Assert
        Assert.False(before.IsAllowed);
        Assert.True(after.IsAllowed);
    }

    [Theory]
    [InlineData(SaveReportSubscriptionTool.TheName)]
    [InlineData(SendReportSubscriptionTool.TheName)]
    public async Task ASubscription_NeedsToManageSubscriptions_AndToOpenTheReportItEmails(string toolName)
    {
        // Act & Assert
        Assert.True((await DecideSubscriptionAsync(toolName, Id("s1"), null, _manageSubscriptions, _viewSales)).IsAllowed);
        Assert.False((await DecideSubscriptionAsync(toolName, Id("s1"), null, _manageSubscriptions)).IsAllowed);
        Assert.False((await DecideSubscriptionAsync(toolName, Id("s1"), null, _viewSales)).IsAllowed);
    }

    [Theory]
    [InlineData(SaveReportSubscriptionTool.TheName)]
    [InlineData(SendReportSubscriptionTool.TheName)]
    public async Task ASubscriptionThatAttachesAFile_NeedsToExportTheReport(string toolName)
    {
        // Act & Assert
        Assert.True((await DecideSubscriptionAsync(toolName, Id("s1"), "csv", _manageSubscriptions, _viewSales, _exportSales)).IsAllowed);
        Assert.False((await DecideSubscriptionAsync(toolName, Id("s1"), "csv", _manageSubscriptions, _viewSales)).IsAllowed);
    }

    [Fact]
    public async Task SavingASubscription_ChecksTheReportAndTheFileOfTheCall()
    {
        // Arrange
        var withFile = new Dictionary<string, object> { ["report"] = SalesTestReport.Name, ["attachmentFormat"] = "csv" };
        var withoutFile = Id("s1");
        withoutFile["attachmentFormat"] = "None";

        // Act & Assert
        Assert.False((await DecideSubscriptionAsync(SaveReportSubscriptionTool.TheName, withFile, null, _manageSubscriptions)).IsAllowed);
        Assert.False((await DecideSubscriptionAsync(SaveReportSubscriptionTool.TheName, withFile, null, _manageSubscriptions, _viewSales)).IsAllowed);
        Assert.True((await DecideSubscriptionAsync(SaveReportSubscriptionTool.TheName, withFile, null, _manageSubscriptions, _viewSales, _exportSales)).IsAllowed);
        Assert.True((await DecideSubscriptionAsync(SaveReportSubscriptionTool.TheName, withoutFile, "csv", _manageSubscriptions, _viewSales)).IsAllowed);
    }

    [Fact]
    public async Task SendingASubscription_IgnoresAReportTheCallNames()
    {
        // Arrange
        var arguments = Id("s1");
        arguments["report"] = "unknown-report";

        // Act & Assert
        Assert.False((await DecideSubscriptionAsync(SendReportSubscriptionTool.TheName, arguments, null, _manageSubscriptions)).IsAllowed);
    }

    private async Task<AIToolAccessDecision> DecideAsync(string toolName, Dictionary<string, object> arguments, params string[] granted)
        => await AIToolAccessTestServices.DecideAsync(toolName, new CallServices(_harness.Build(true, granted)), arguments);

    private static async Task<AIToolAccessDecision> DecideSubscriptionAsync(string toolName, Dictionary<string, object> arguments, string storedAttachmentFormat, params string[] granted)
    {
        var store = new Mock<IReportSubscriptionStore>();
        store.Setup(value => value.FindByIdAsync("s1", It.IsAny<CancellationToken>()))
            .Returns(() => ValueTask.FromResult(new ReportSubscription { ItemId = "s1", ReportName = SalesTestReport.Name, AttachmentFormat = storedAttachmentFormat }));

        var services = AgentToolTestContext.CreateServices(authorize: (permission, _) => granted.Contains(permission.Name, StringComparer.Ordinal));

        services.AddSingleton<SalesTestReport>();
        services.AddSingleton(Options.Create(new ReportOptions().Add(ReportDescriptor.Create<SalesTestReport>())));
        services.AddSingleton<IReportManager, ReportManager>();
        services.AddSingleton(store.Object);

        await using var provider = services.BuildServiceProvider();

        return await AIToolAccessTestServices.DecideAsync(toolName, provider, arguments);
    }

    private static Dictionary<string, object> Id(string id)
        => new() { ["id"] = id };

    private static ReportView View(string id, string ownerId)
        => new()
        {
            ItemId = id,
            DisplayText = id,
            OwnerId = ownerId,
            Query = ReportToolHarness.Report().Query,
        };

    // The harness keeps the caller in the request only. A rule reads the caller a chat publishes.
    private sealed class CallServices : IServiceProvider
    {
        private readonly IServiceProvider _services;
        private readonly UserAccessor _userAccessor;

        public CallServices(IServiceProvider services)
        {
            _services = services;
            _userAccessor = new UserAccessor(services.GetRequiredService<IHttpContextAccessor>());
        }

        public object GetService(Type serviceType)
            => serviceType == typeof(IUserAccessor) ? _userAccessor : _services.GetService(serviceType);
    }
}
