using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Banking.AchOrigination.Reports;
using CrestApps.OrchardCore.Tests.Doubles;

namespace CrestApps.OrchardCore.Tests.AchOrigination;

/// <summary>
/// The ACH return rates report alerts when an originator's debits pass one of its limits.
/// </summary>
public sealed class AchReturnRatesReportTests
{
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
