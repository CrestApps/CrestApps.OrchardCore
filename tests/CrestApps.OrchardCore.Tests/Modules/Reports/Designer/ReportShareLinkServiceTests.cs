using CrestApps.OrchardCore.Reports;
using CrestApps.OrchardCore.Reports.Designer.Models;
using CrestApps.OrchardCore.Reports.Designer.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.DataPipelines.SharedLinks;

namespace CrestApps.OrchardCore.Tests.Modules.Reports.Designer;

/// <summary>
/// The Report Builder's share dialog lists, creates and revokes a report's links through
/// <see cref="ReportShareLinkService"/>. These tests pin what the designer API did before the code moved there: the
/// link asked for, a refused link reported with its reason and nothing else done, and a revoke that touches only a link
/// of that report.
/// </summary>
public sealed class ReportShareLinkServiceTests
{
    private static readonly ReportDesign _design = new() { ItemId = "report-1", DisplayText = "Sales by region" };

    private readonly Mock<ISharedLinkManager> _links = new();

    /// <summary>
    /// A link is created for the report with the recipients trimmed and without blanks, the lifetime in days, no
    /// negative use limit, the email choice, and the note and export choice kept on the link.
    /// </summary>
    [Fact]
    public async Task CreateAsync_AsksForTheLinkTheDesignerAskedFor()
    {
        // Arrange
        SharedLinkRequest asked = null;
        var link = new SharedLink { LinkId = "link-1", Kind = ReportsConstants.SharedLinkKind, ResourceId = "report-1" };
        _links.Setup(manager => manager.CreateAsync(It.IsAny<SharedLinkRequest>(), It.IsAny<CancellationToken>()))
            .Callback((SharedLinkRequest request, CancellationToken _) => asked = request)
            .ReturnsAsync(new SharedLinkResult { Link = link, Url = "/SharedLinks/link-1?token=secret" });

        // Act
        var outcome = await Service().CreateAsync(_design, new ReportShareLinkRequest
        {
            Recipients = [" jane ", "", "  ", "bob@example.com"],
            Note = "  For the board  ",
            ExpiresAfterDays = 3,
            MaxUses = -4,
            AllowExport = true,
            NotifyByEmail = false,
        }, "admin", TestContext.Current.CancellationToken);

        // Assert
        Assert.Same(link, outcome.Result.Link);
        Assert.Null(outcome.Error);
        Assert.Equal((ReportsConstants.SharedLinkKind, "report-1", "Sales by region", "Sales by region"), (asked.Kind, asked.ResourceId, asked.Title, asked.SourceName));
        Assert.Equal(["jane", "bob@example.com"], asked.Recipients);
        Assert.Equal(TimeSpan.FromDays(3), asked.Lifetime);
        Assert.Equal(0, asked.MaxUses);
        Assert.False(asked.NotifyByEmail);
        Assert.Equal("For the board", asked.Message);
        Assert.Equal("true", asked.Properties[ReportSharedLinkHandler.AllowExportProperty]);
        Assert.Equal("For the board", asked.Properties[ReportSharedLinkHandler.NoteProperty]);
    }

    /// <summary>
    /// A link without a note keeps no note, and one without export says so.
    /// </summary>
    [Fact]
    public async Task CreateAsync_WithoutANoteOrExport_KeepsNoNote_AndRefusesExport()
    {
        // Arrange
        SharedLinkRequest asked = null;
        _links.Setup(manager => manager.CreateAsync(It.IsAny<SharedLinkRequest>(), It.IsAny<CancellationToken>()))
            .Callback((SharedLinkRequest request, CancellationToken _) => asked = request)
            .ReturnsAsync(new SharedLinkResult { Link = new SharedLink { LinkId = "link-1" } });

        // Act
        await Service().CreateAsync(_design, new ReportShareLinkRequest { Recipients = ["jane"], Note = "   " }, "admin", TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(asked.Message);
        Assert.Equal("false", asked.Properties[ReportSharedLinkHandler.AllowExportProperty]);
        Assert.False(asked.Properties.ContainsKey(ReportSharedLinkHandler.NoteProperty));
        Assert.Equal(TimeSpan.FromDays(7), asked.Lifetime);
        Assert.True(asked.NotifyByEmail);
    }

    /// <summary>
    /// A link the shared links refuse, such as one for a person who is not a user, is reported with the reason.
    /// </summary>
    [Fact]
    public async Task CreateAsync_WhenTheLinkIsRefused_ReportsTheReason()
    {
        // Arrange
        _links.Setup(manager => manager.CreateAsync(It.IsAny<SharedLinkRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("'stranger' is not a user of the site."));

        // Act
        var outcome = await Service().CreateAsync(_design, new ReportShareLinkRequest { Recipients = ["stranger"] }, "admin", TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(outcome.Result);
        Assert.Equal("'stranger' is not a user of the site.", outcome.Error);
    }

    /// <summary>
    /// The report's links are those of its kind and id.
    /// </summary>
    [Fact]
    public async Task ListAsync_ListsTheLinksOfTheReport()
    {
        // Arrange
        IReadOnlyList<SharedLink> links = [new SharedLink { LinkId = "link-1" }];
        _links.Setup(manager => manager.ListAsync(ReportsConstants.SharedLinkKind, "report-1", It.IsAny<CancellationToken>())).ReturnsAsync(links);

        // Act
        var listed = await Service().ListAsync(_design, TestContext.Current.CancellationToken);

        // Assert
        Assert.Same(links, listed);
    }

    /// <summary>
    /// A link of the report is revoked.
    /// </summary>
    [Fact]
    public async Task RevokeAsync_RevokesALinkOfTheReport()
    {
        // Arrange
        var link = new SharedLink { LinkId = "link-1", Kind = ReportsConstants.SharedLinkKind, ResourceId = "report-1" };
        _links.Setup(manager => manager.GetAsync("link-1", It.IsAny<CancellationToken>())).ReturnsAsync(link);

        // Act
        var revoked = await Service().RevokeAsync(_design, "link-1", "admin", TestContext.Current.CancellationToken);

        // Assert
        Assert.Same(link, revoked);
        _links.Verify(manager => manager.RevokeAsync(link, It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// A link that is missing, of another report, or of another kind is not revoked, and is reported as not found.
    /// </summary>
    [Theory]
    [InlineData("missing", null, null)]
    [InlineData("link-1", "Report", "report-2")]
    [InlineData("link-1", "DataPipeline", "report-1")]
    public async Task RevokeAsync_LeavesALinkThatIsNotOfTheReport(string linkId, string kind, string resourceId)
    {
        // Arrange
        _links.Setup(manager => manager.GetAsync("link-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SharedLink { LinkId = "link-1", Kind = kind == "Report" ? ReportsConstants.SharedLinkKind : kind, ResourceId = resourceId });

        // Act
        var revoked = await Service().RevokeAsync(_design, linkId, "admin", TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(revoked);
        _links.Verify(manager => manager.RevokeAsync(It.IsAny<SharedLink>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private ReportShareLinkService Service()
        => new(_links.Object, NullLogger<ReportShareLinkService>.Instance);
}
