using System.Security.Claims;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Banking.AchOrigination.Reports;
using CrestApps.OrchardCore.Reports;
using CrestApps.OrchardCore.Reports.Models;
using CrestApps.OrchardCore.SourceAccess;
using CrestApps.OrchardCore.Tests.Doubles;
using Moq;

namespace CrestApps.OrchardCore.Tests.AchOrigination;

/// <summary>
/// The ACH return rates report alerts when an originator's debits pass one of its limits.
/// </summary>
public sealed class AchReturnRatesReportTests
{
    [Fact]
    public async Task RunAsync_LeavesOutFilesThatWereNotSent()
    {
        // Arrange: one file sent, one waiting and one being sent when something failed.
        var context = new AchOriginationTestContext();
        context.Handlers.Add(new RecordingAchEntryHandler());
        var profile = await context.OriginatorAsync();
        var account = await context.AccountAsync();
        var files = new List<AchOriginatedFile>();

        foreach (var name in new[] { "sent", "waiting", "sending" })
        {
            files.Add((await context.FileService.CreateAsync(AchOriginationTestContext.Request(profile, name, AchOriginationTestContext.Entry(account, name, 10m, debit: true)), TestContext.Current.CancellationToken)).File);
        }

        await context.FileService.MarkTransmittedAsync(files[0].ItemId, cancellationToken: TestContext.Current.CancellationToken);
        await context.FileService.ClaimAsync(files[2].ItemId, "Nightly", TestContext.Current.CancellationToken);
        await context.ReturnService.ImportAsync(new AchReturnImportRequest { Content = AchReturnFiles.Build(AchReturnFiles.Return(context.Entries.Entries[0], "R10")) }, TestContext.Current.CancellationToken);

        var access = new Mock<ISourceAccessService>();
        access.Setup(service => service.GetFilterAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<SourceAccessLevel>(), It.IsAny<CancellationToken>())).ReturnsAsync(SourceAccessFilter.Unrestricted);
        var filter = new ReportFilter();
        filter.SetDateRange(new ReportDateRange { FromUtc = context.Banking.Now.AddDays(-1), ToUtc = context.Banking.Now.AddDays(1), Key = "custom" });

        // Act
        var document = await new AchReturnRatesReport(context.Profiles, context.Files, context.Entries, access.Object, RecipeRoundTrip.Localizer<AchReturnRatesReport>())
            .RunAsync(new ReportContext(filter), TestContext.Current.CancellationToken);

        // Assert: one entry sent and returned, not one of three.
        var metrics = document.Sections[0].Metrics;
        Assert.Equal(["1", "1"], metrics.Take(2).Select(metric => metric.Value));
    }

    [Fact]
    public void Build_AlertsOnDebitsOverALimit_AndNeverOnCredits()
    {
        // Arrange: exactly at the unauthorized limit, one over it, and credits far over all of them.
        var profile = new AchOriginatorProfile { Name = "Collections", UnauthorizedReturnRateLimit = 0.5m, AdministrativeReturnRateLimit = 3m, OverallReturnRateLimit = 15m };
        AchReturnRates[] rows =
        [
            new(profile, true, 1000, 5, 5, 0),
            new(profile, true, 1000, 160, 6, 31),
            new(profile, false, 10, 9, 5, 4),
        ];

        // Act
        var document = AchReturnRatesReport.Build(rows, RecipeRoundTrip.Localizer<AchReturnRatesReport>());

        // Assert
        var table = document.Sections[1];
        Assert.Equal("-", table.Rows[0].Cells[7]);
        Assert.Contains("Unauthorized", table.Rows[1].Cells[7], StringComparison.Ordinal);
        Assert.Contains("Administrative", table.Rows[1].Cells[7], StringComparison.Ordinal);
        Assert.Contains("Overall", table.Rows[1].Cells[7], StringComparison.Ordinal);
        Assert.Equal("-", table.Rows[2].Cells[7]);
        Assert.Equal("1", document.Sections[0].Metrics[3].Value);
        Assert.Equal((0.006m, 0.031m, 0.16m), (rows[1].UnauthorizedRate, rows[1].AdministrativeRate, rows[1].OverallRate));
    }

    [Fact]
    public void Build_WithNothingSent_SaysSo()
    {
        var document = AchReturnRatesReport.Build([], RecipeRoundTrip.Localizer<AchReturnRatesReport>());

        Assert.Empty(document.Sections[1].Rows);
        Assert.NotEmpty(document.Sections[1].EmptyMessage);
    }
}
