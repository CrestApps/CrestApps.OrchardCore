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
        var page = InventoryPage.Write("Change", "`a`", "`b`", rows, [], InventoryComparer.FindGone(before, after));

        // Assert
        Assert.Contains("| Blog | New | 1 | 0 | 0 | 0 | 0 | 0 | None | No test names it |\n", page, StringComparison.Ordinal);
        Assert.Contains("| Dialer | Gone |", page, StringComparison.Ordinal);
        Assert.Contains("- Features: `CrestApps.OrchardCore.Dialer`\n", page, StringComparison.Ordinal);
        Assert.Empty(InventoryPage.FindMissing(page, after));
    }

    [Fact]
    public void FindMissing_AModuleWithoutARow_IsReported()
    {
        // Arrange
        var before = SideInventoryReader.Read(new SourceTreeStub().WithModule("Shop"));
        var page = InventoryPage.Write("Change", "`a`", "`b`", InventoryComparer.Compare(before, before, []), [], InventoryComparer.FindGone(before, before));
        var after = SideInventoryReader.Read(new SourceTreeStub().WithModule("Shop").WithModule("Shop.Gifts"));

        // Act
        var missing = InventoryPage.FindMissing(page, after);

        // Assert: "Shop" has a row, and that is not a row for "Shop.Gifts".
        Assert.Equal(["module CrestApps.OrchardCore.Shop.Gifts", "feature CrestApps.OrchardCore.Shop.Gifts"], missing);
    }

    [Fact]
    public void FindMissing_AFeatureOrAMigrationClassWithoutARow_IsReported()
    {
        // Arrange
        var before = SideInventoryReader.Read(new SourceTreeStub().WithModule("Shop"));
        var page = InventoryPage.Write("Change", "`a`", "`b`", InventoryComparer.Compare(before, before, []), [], InventoryComparer.FindGone(before, before));
        var after = SideInventoryReader.Read(new SourceTreeStub()
            .With("src/Modules/CrestApps.OrchardCore.Shop/Manifest.cs", "[assembly: Feature(Id = \"CrestApps.OrchardCore.Shop\")][assembly: Feature(Id = \"CrestApps.OrchardCore.Shop.Gifts\")]")
            .With("src/Modules/CrestApps.OrchardCore.Shop/Migrations.cs", "class OrderMigrations : DataMigration { int Create() => 1; }"));

        // Act
        var missing = InventoryPage.FindMissing(page, after);

        // Assert
        Assert.Equal(["feature CrestApps.OrchardCore.Shop.Gifts", "migration class OrderMigrations"], missing);
    }

    [Fact]
    public void FindMissing_ARowThatSaysGone_DoesNotCount()
    {
        // Arrange
        var with = SideInventoryReader.Read(new SourceTreeStub().WithModule("Shop").WithModule("Dialer"));
        var without = SideInventoryReader.Read(new SourceTreeStub().WithModule("Shop"));
        var page = InventoryPage.Write("Change", "`a`", "`b`", InventoryComparer.Compare(with, without, []), [], InventoryComparer.FindGone(with, without));

        // Act
        var missing = InventoryPage.FindMissing(page, with);

        // Assert
        Assert.Equal(["module CrestApps.OrchardCore.Dialer", "feature CrestApps.OrchardCore.Dialer"], missing);
    }

    [Fact]
    public void Write_AChangedModule_ShowsWhatCameAndWhatWent()
    {
        // Arrange
        const string path = "src/Modules/CrestApps.OrchardCore.Shop/Shop.cs";
        var before = SideInventoryReader.Read(new SourceTreeStub().WithModule("Shop").With(path, "public class A; public class OldMigrations : DataMigration { int Create() => 1; }"));
        var after = SideInventoryReader.Read(new SourceTreeStub()
            .WithModule("Shop")
            .With(path, "public class B; public class C; public class NewMigrations : DataMigration { int Create() => 4; }")
            .With("tests/CrestApps.OrchardCore.Tests/ShopTests.cs", "using CrestApps.OrchardCore.Shop;"));

        // Act
        var page = InventoryPage.Write("Change", "`a`", "`b`", InventoryComparer.Compare(before, after, [path]), [], InventoryComparer.FindGone(before, after));

        // Assert
        Assert.Contains("| Shop | Changed | 1 | 1 (+1, -1) | 0 | 0 | 0 | 3 (+3, -2) | Unit | No test on a site names it |\n", page, StringComparison.Ordinal);
        Assert.Contains("| `NewMigrations` | Shop | New | 4 | - |\n", page, StringComparison.Ordinal);
        Assert.Contains("| `OldMigrations` | Shop | Gone | - | - |\n", page, StringComparison.Ordinal);
        Assert.Contains("| Modules and themes: changed | 1 |\n", page, StringComparison.Ordinal);
        Assert.Contains("| Migration classes added to projects that both sides have | 1 |\n", page, StringComparison.Ordinal);
        Assert.Contains("| Modules no test on a site names | 1 |\n", page, StringComparison.Ordinal);
    }

    [Fact]
    public void Write_OnlyChanged_LeavesOutModulesThatAreTheSame()
    {
        // Arrange
        var before = SideInventoryReader.Read(new SourceTreeStub().WithModule("Shop").WithModule("Tags"));
        var rows = InventoryComparer.Compare(before, before, ["src/Modules/CrestApps.OrchardCore.Shop/Order.cs"]);

        // Act
        var page = InventoryPage.Write("Change", "`a`", "`b`", rows, [], InventoryComparer.FindGone(before, before), onlyChanged: true);

        // Assert
        Assert.Contains("| Shop | Changed |", page, StringComparison.Ordinal);
        Assert.DoesNotContain("| Tags |", page, StringComparison.Ordinal);
    }
}
