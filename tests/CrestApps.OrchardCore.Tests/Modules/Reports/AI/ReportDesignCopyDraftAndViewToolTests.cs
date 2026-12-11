using CrestApps.OrchardCore.Reports.AI;
using CrestApps.OrchardCore.Reports.Designer;
using CrestApps.OrchardCore.Reports.Designer.Models;
using CrestApps.OrchardCore.Reports.Designer.Services;
using CrestApps.OrchardCore.Tests.Modules.Reports.Designer.Module;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using AgentToolTestContext = CrestApps.OrchardCore.Tests.Agent.AgentToolTestContext;

namespace CrestApps.OrchardCore.Tests.Modules.Reports.AI;

/// <summary>
/// <c>cloneReportDesign</c> copies a report the caller may open into a new one they own, shared with nobody, as the
/// report list's Clone does; <c>discardReportDesignDraft</c> throws away a report's unpublished builder changes for
/// someone who may change it; <c>refreshReportView</c> refreshes a scheduled view for someone who may change it.
/// </summary>
public sealed class ReportDesignCopyDraftAndViewToolTests : IAsyncLifetime
{
    private static readonly string _design = ReportDesignerPermissions.ManageOwnReportDesigns.Name;
    private static readonly string _viewAll = ReportDesignerPermissions.ViewAllReportDesigns.Name;

    private ReportToolHarness _harness;

    public async ValueTask InitializeAsync()
    {
        _harness = await ReportToolHarness.CreateAsync();

        var report = ReportToolHarness.Report();

        report.SharedUserNames = ["jane"];
        await _harness.Designs.CreateAsync(report, TestContext.Current.CancellationToken);
        await _harness.Views.CreateAsync(new ReportView
        {
            ItemId = "v1",
            DisplayText = "Orders view",
            OwnerId = ReportToolHarness.OwnerId,
            Query = ReportToolHarness.Report().Query,
        }, TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync()
        => await _harness.DisposeAsync();

    [Theory]
    [InlineData(CloneReportDesignTool.TheName)]
    [InlineData(DiscardReportDesignDraftTool.TheName)]
    [InlineData(RefreshReportViewTool.TheName)]
    public async Task Tool_RefusesACallerWhoIsNotSignedIn_OrMayNotChangeTheReport(string toolName)
    {
        // Arrange
        var id = toolName == RefreshReportViewTool.TheName ? "v1" : "r1";

        // Act
        var anonymous = await InvokeAsync(toolName, _harness.Build(signedIn: false, _design, _viewAll), new() { ["id"] = id });
        var stranger = await InvokeAsync(toolName, _harness.Build(true), new() { ["id"] = id });

        // Assert
        Assert.Equal(ReportsAIToolBase.NotAllowedMessage, anonymous);
        Assert.Equal(ReportsAIToolBase.NotAllowedMessage, stranger);
        Assert.Single(await _harness.Designs.GetAllAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task CloneReportDesign_CopiesTheReportIntoOneTheCallerOwns_SharedWithNobody()
    {
        // Arrange
        var services = _harness.Build(true, _viewAll, _design);

        // Act
        var json = AgentToolTestContext.ReadJson(await InvokeAsync(CloneReportDesignTool.TheName, services, new() { ["id"] = "r1" }));
        var copy = await _harness.Designs.FindByIdAsync(json.GetProperty("id").GetString(), TestContext.Current.CancellationToken);
        var original = await _harness.Designs.FindByIdAsync("r1", TestContext.Current.CancellationToken);

        // Assert
        Assert.True(json.GetProperty("cloned").GetBoolean());
        Assert.Equal("Sales by customer (copy)", copy.DisplayText);
        Assert.Equal(ReportToolHarness.CallerId, copy.OwnerId);
        Assert.Empty(copy.SharedUserNames ?? []);
        Assert.Equal(original.Query.Columns.Count, copy.Query.Columns.Count);
        Assert.Equal(new[] { "jane" }, original.SharedUserNames);
    }

    [Fact]
    public async Task CloneReportDesign_NeedsThePermissionToDesignReports()
    {
        // Act
        var result = await InvokeAsync(CloneReportDesignTool.TheName, _harness.Build(true, _viewAll), new() { ["id"] = "r1" });

        // Assert
        Assert.Equal(ReportsAIToolBase.NotAllowedMessage, result);
        Assert.Single(await _harness.Designs.GetAllAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task DiscardReportDesignDraft_ThrowsAwayTheBuildersChanges_AndKeepsThePublishedReport()
    {
        // Arrange
        await _harness.Designs.UpdateAsync(ReportToolHarness.Report(ownerId: ReportToolHarness.CallerId), TestContext.Current.CancellationToken);
        var services = _harness.Build(true, _design);
        var history = services.GetRequiredService<ReportDesignHistoryService>();
        var design = await _harness.Designs.FindByIdAsync("r1", TestContext.Current.CancellationToken);
        var draft = design.Clone();
        draft.DisplayText = "Work in progress";
        await history.SaveDraftAsync(design, draft, 0, force: false, ReportDesignerPrincipals.User("bob", "Bob"));

        // Act
        var json = AgentToolTestContext.ReadJson(await InvokeAsync(DiscardReportDesignDraftTool.TheName, services, new() { ["id"] = "r1" }));
        var again = AgentToolTestContext.ReadJson(await InvokeAsync(DiscardReportDesignDraftTool.TheName, _harness.Build(true, _design), new() { ["id"] = "r1" }));
        var workingCopy = await history.GetWorkingCopyAsync(design);

        // Assert
        Assert.True(json.GetProperty("discarded").GetBoolean());
        Assert.Equal("Bob", json.GetProperty("changesBy").GetString());
        Assert.False(workingCopy.HasDraft);
        Assert.False(again.GetProperty("discarded").GetBoolean());
        Assert.Equal("Sales by customer", (await _harness.Designs.FindByIdAsync("r1", TestContext.Current.CancellationToken)).DisplayText);
    }

    [Fact]
    public async Task RefreshReportView_SaysAViewThatRunsLiveStoresNoRows()
    {
        // Arrange
        var view = await _harness.Views.FindByIdAsync("v1", TestContext.Current.CancellationToken);
        view.OwnerId = ReportToolHarness.CallerId;
        await _harness.Views.UpdateAsync(view, TestContext.Current.CancellationToken);

        // Act
        var json = AgentToolTestContext.ReadJson(await InvokeAsync(RefreshReportViewTool.TheName, _harness.Build(true, _design), new() { ["id"] = "v1" }));
        var missing = await InvokeAsync(RefreshReportViewTool.TheName, _harness.Build(true, _design), new() { ["id"] = "nope" });

        // Assert
        Assert.False(json.GetProperty("refreshed").GetBoolean());
        Assert.Equal("NotScheduled", json.GetProperty("status").GetString());
        Assert.Contains("runs live", json.GetProperty("error").GetString());
        Assert.StartsWith("There is no report view with the id 'nope'", missing, StringComparison.Ordinal);
    }

    private static Task<string> InvokeAsync(string toolName, IServiceProvider services, Dictionary<string, object> arguments)
    {
        AIFunction tool = toolName switch
        {
            CloneReportDesignTool.TheName => new CloneReportDesignTool(),
            DiscardReportDesignDraftTool.TheName => new DiscardReportDesignDraftTool(),
            _ => new RefreshReportViewTool(),
        };

        return AgentToolTestContext.InvokeAsync(tool, services, arguments);
    }
}
