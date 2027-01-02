using CrestApps.OrchardCore.Verification.Inventory;

namespace CrestApps.OrchardCore.Verification.Tests.Inventory;

public sealed class InventoryComparerTests
{
    private const string Migration = "src/Modules/CrestApps.OrchardCore.Shop/Migrations/OrderMigrations.cs";

    [Fact]
    public void Compare_TellsNewChangedSameAndGoneModulesApart()
    {
        // Arrange
        var before = SideInventoryReader.Read(new SourceTreeStub().WithModule("Dialer").WithModule("Shop").WithModule("Tags"));
        var after = SideInventoryReader.Read(new SourceTreeStub().WithModule("Blog").WithModule("Shop").WithModule("Tags"));

        // Act
        var rows = InventoryComparer.Compare(before, after, ["src/Core/CrestApps.OrchardCore.Shop.Core/Order.cs", "src/Modules/README.md", "docs/Tags.md"]);

        // Assert
        Assert.Equal(
            [("Blog", ModuleState.New), ("Dialer", ModuleState.Gone), ("Shop", ModuleState.Changed), ("Tags", ModuleState.Same)],
            rows.Select(row => (row.Module.Name.Split('.').Last(), row.State)));
    }

    [Fact]
    public void Compare_ListsTheStepsOnlyAnExistingSiteRuns()
    {
        // Arrange
        var before = SideInventoryReader.Read(new SourceTreeStub().WithModule("Shop").With(Migration, "class OrderMigrations : DataMigration { int Create() => 2; int UpdateFrom1() => 2; }"));
        var after = SideInventoryReader.Read(new SourceTreeStub()
            .WithModule("Shop")
            .With(Migration, "class OrderMigrations : DataMigration { int Create() => 3; int UpdateFrom1() => 2; int UpdateFrom2() => 3; } class NewMigrations : DataMigration { int Create() => 2; int UpdateFrom1() => 2; }"));

        // Act
        var row = Assert.Single(InventoryComparer.Compare(before, after, [Migration]));

        // Assert: a class the older side doesn't have starts at its newest version, so none of its steps run.
        Assert.Equal(["OrderMigrations from 2"], row.AddedUpdateSteps);
        Assert.Equal(["NewMigrations"], row.Migrations.Added);
    }

    [Fact]
    public void FindGone_ANameThatMovedToAnotherProject_IsNotGone()
    {
        // Arrange
        const string declaration = "class P { static readonly Permission A = new(\"ManageTenants\", \"\"); }";
        var before = SideInventoryReader.Read(new SourceTreeStub()
            .WithModule("Shop")
            .With("src/Modules/CrestApps.OrchardCore.Shop/P.cs", declaration)
            .With("src/Modules/CrestApps.OrchardCore.Shop/Q.cs", "class Q { static readonly Permission B = new(\"ManageCarts\", \"\"); }"));
        var after = SideInventoryReader.Read(new SourceTreeStub().WithModule("Shop").With("src/Core/CrestApps.OrchardCore.Core/P.cs", declaration));

        // Act
        var gone = InventoryComparer.FindGone(before, after);

        // Assert
        Assert.Equal(["ManageCarts"], gone.Permissions);
        Assert.Empty(gone.Features);
    }
}
