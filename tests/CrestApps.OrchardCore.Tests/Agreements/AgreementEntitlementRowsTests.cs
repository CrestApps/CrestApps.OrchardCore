using CrestApps.OrchardCore.Agreements.Drivers;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.ViewModels;

namespace CrestApps.OrchardCore.Tests.Agreements;

public sealed class AgreementEntitlementRowsTests
{
    [Fact]
    public void EntitlementsEditor_SetsTheOverageRateOfHoursOnly()
    {
        // Arrange
        var stored = new AgreementEntitlement { Id = "old", Kind = EntitlementKind.Hours, Amount = 600, OverageRate = 120m };
        var rows = new[]
        {
            new EntitlementRowViewModel { Kind = EntitlementKind.Hours, Amount = 10, OverageRate = 150m },
            new EntitlementRowViewModel { Kind = EntitlementKind.Incidents, Amount = 5, OverageRate = 80m },
            new EntitlementRowViewModel { Id = "old", Kind = EntitlementKind.Hours, Amount = 10, OverageRate = null },
        };

        // Act
        var entitlements = AgreementEntitlementRows.Apply([stored], rows, purchasedUtc: null, setsPrices: true);
        var row = AgreementEntitlementRows.ToRow(entitlements[0]);

        // Assert
        Assert.Equal([150m, null, null], entitlements.Select(entitlement => entitlement.OverageRate));
        Assert.Equal(150m, row.OverageRate);
    }
}
