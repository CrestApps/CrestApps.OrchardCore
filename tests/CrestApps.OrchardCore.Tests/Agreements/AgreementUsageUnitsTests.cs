using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Agreements;

/// <summary>
/// Usage in units (WP06-T02): an entry counts minutes by default, as every existing provider reports it, or an amount
/// of money or a number of incidents; the hours of an agreement count only minutes.
/// </summary>
public sealed class AgreementUsageUnitsTests
{
    [Fact]
    public void AnEntry_CountsMinutesByDefault_OrItsQuantity()
    {
        // Arrange
        var time = new AgreementUsage { Minutes = 30.0000004 };
        var money = new AgreementUsage { Unit = AgreementUsageUnit.Money, Quantity = 125.50m, Currency = "USD", Minutes = 99 };
        var incident = new AgreementUsage { Unit = AgreementUsageUnit.Incidents, Quantity = 1 };

        // Act
        var amounts = new[] { time.Amount, money.Amount, incident.Amount };

        // Assert
        Assert.Equal(AgreementUsageUnit.Minutes, time.Unit);
        Assert.Equal([30m, 125.50m, 1m], amounts);
    }

    [Fact]
    public async Task TheHoursBalance_CountsOnlyMinutes()
    {
        // Arrange
        var now = AgreementsTests.Noon;
        var agreement = new Agreement
        {
            ItemId = "gold",
            Status = AgreementStatus.Active,
            StartDate = new DateOnly(2026, 1, 1),
            Hours = new AgreementHours { Kind = AgreementHoursKind.Block, Hours = 10 },
        };
        var provider = new Mock<IAgreementUsageProvider>();
        provider.SetupGet(value => value.Name).Returns("Test");
        provider.Setup(value => value.ListAsync(agreement, It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new AgreementUsage { StartUtc = now.AddDays(-3), Minutes = 90 },
                new AgreementUsage { StartUtc = now.AddDays(-2), Unit = AgreementUsageUnit.Money, Quantity = 400, Currency = "USD", Minutes = 400 },
                new AgreementUsage { StartUtc = now.AddDays(-1), Unit = AgreementUsageUnit.Incidents, Quantity = 1, Minutes = 60 },
            ]);
        var service = new AgreementBalanceService(null, new AgreementStore(null), [provider.Object], Mock.Of<IClock>(value => value.UtcNow == now), NullLogger<AgreementBalanceService>.Instance);

        // Act
        var balance = await service.GetBalanceAsync(agreement, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(90, balance.UsedMinutes);
        Assert.Single(balance.Entries);
    }
}
