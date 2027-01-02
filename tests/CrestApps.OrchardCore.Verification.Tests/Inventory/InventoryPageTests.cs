using CrestApps.OrchardCore.Verification.Inventory;

namespace CrestApps.OrchardCore.Verification.Tests.Inventory;

public sealed class InventoryPageTests
{
    [Fact]
    public void Write_GivesEveryModuleARow()
    {
        // Arrange
        var before = SideInventoryReader.Read(new SourceTreeStub().WithModule("Dialer").WithModule("Tags"));
        var after = SideInventoryReader.Read(new SourceTreeStub().WithModule("Blog").WithModule("Tags"));
        var rows = InventoryComparer.Compare(before, after, []);

        // Act
        var page = InventoryPage.Write("Change", "`a`", "`b`", rows, InventoryComparer.FindGone(before, after));

        // Assert
        Assert.Contains("| Blog | New | 1 | 0 | 0 | 0 | 0 | 0 | None | No test names it |\n", page, StringComparison.Ordinal);
        Assert.Contains("| Dialer | Gone |", page, StringComparison.Ordinal);
        Assert.Contains("- Features: `CrestApps.OrchardCore.Dialer`\n", page, StringComparison.Ordinal);
        Assert.Empty(InventoryPage.FindMissingModules(page, after));
    }

    [Fact]
    public void FindMissingModules_AModuleWithoutARow_IsReported()
    {
        // Arrange
        var before = SideInventoryReader.Read(new SourceTreeStub().WithModule("Shop"));
        var page = InventoryPage.Write("Change", "`a`", "`b`", InventoryComparer.Compare(before, before, []), InventoryComparer.FindGone(before, before));
        var after = SideInventoryReader.Read(new SourceTreeStub().WithModule("Shop").WithModule("Shop.Gifts"));

        // Act
        var missing = InventoryPage.FindMissingModules(page, after);

        // Assert: "Shop" has a row, and that is not a row for "Shop.Gifts".
        Assert.Equal(["CrestApps.OrchardCore.Shop.Gifts"], missing);
    }

    [Fact]
    public void Write_OnlyChanged_LeavesOutModulesThatAreTheSame()
    {
        // Arrange
        var before = SideInventoryReader.Read(new SourceTreeStub().WithModule("Shop").WithModule("Tags"));
        var rows = InventoryComparer.Compare(before, before, ["src/Modules/CrestApps.OrchardCore.Shop/Order.cs"]);

        // Act
        var page = InventoryPage.Write("Change", "`a`", "`b`", rows, InventoryComparer.FindGone(before, before), onlyChanged: true);

        // Assert
        Assert.Contains("| Shop | Changed |", page, StringComparison.Ordinal);
        Assert.DoesNotContain("| Tags |", page, StringComparison.Ordinal);
    }
}
