using CrestApps.OrchardCore.Verification.Inventory;

namespace CrestApps.OrchardCore.Verification.Tests.Inventory;

public sealed class SideInventoryReaderTests
{
    private const string Shop = "CrestApps.OrchardCore.Shop";

    [Fact]
    public void Read_ModuleWithFeatures_ResolvesIdsAndDependenciesFromConstants()
    {
        // Arrange
        var tree = new SourceTreeStub()
            .With("src/Modules/CrestApps.OrchardCore.Shop/Manifest.cs", """
                using CrestApps.OrchardCore.Shop;
                [assembly: Module(Name = "Shop")]
                [assembly: Feature(Id = ShopConstants.Features.Shop, Dependencies = ["OrchardCore.Contents"])]
                [assembly: Feature(Id = ShopConstants.Features.Gifts, Dependencies = [ShopConstants.Features.Shop])]
                """)
            .With("src/Abstractions/CrestApps.OrchardCore.Shop.Abstractions/ShopConstants.cs", """
                namespace CrestApps.OrchardCore.Shop;
                public static class ShopConstants
                {
                    public static class Features
                    {
                        public const string Shop = "CrestApps.OrchardCore.Shop";
                        public const string Gifts = Shop + ".Gifts";
                    }
                }
                """);

        // Act
        var module = Assert.Single(SideInventoryReader.Read(tree).Modules).Value;

        // Assert
        Assert.Equal([Shop, Shop + ".Gifts"], module.Features.Select(feature => feature.Id));
        Assert.Equal([Shop], module.Features[1].Dependencies);
    }

    [Fact]
    public void Read_ManifestWithoutFeature_CountsTheModuleAsItsFeature()
    {
        // Arrange
        var tree = new SourceTreeStub().WithModule("Shop");

        // Act
        var module = SideInventoryReader.Read(tree).Modules[Shop];

        // Assert
        Assert.Equal(Shop, Assert.Single(module.Features).Id);
    }

    [Fact]
    public void Read_ConstantsOfTheSameNameInTwoModules_TakesTheOneTheFileSees()
    {
        // Arrange
        var tree = new SourceTreeStub()
            .With("src/Modules/CrestApps.OrchardCore.Shop/Manifest.cs", """
                using CrestApps.OrchardCore.Shop;
                [assembly: Feature(Id = FeatureNames.Main)]
                """)
            .With("src/Modules/CrestApps.OrchardCore.Shop/FeatureNames.cs", "namespace CrestApps.OrchardCore.Shop; class FeatureNames { public const string Main = \"shop\"; }")
            .With("src/Modules/CrestApps.OrchardCore.Blog/Manifest.cs", """
                using CrestApps.OrchardCore.Blog;
                [assembly: Feature(Id = FeatureNames.Main)]
                """)
            .With("src/Modules/CrestApps.OrchardCore.Blog/FeatureNames.cs", "namespace CrestApps.OrchardCore.Blog; class FeatureNames { public const string Main = \"blog\"; }");

        // Act
        var modules = SideInventoryReader.Read(tree).Modules;

        // Assert
        Assert.Equal("shop", Assert.Single(modules[Shop].Features).Id);
        Assert.Equal("blog", Assert.Single(modules["CrestApps.OrchardCore.Blog"].Features).Id);
    }

    [Fact]
    public void Read_Migrations_FindsTheLastVersionAndTheUpdateSteps()
    {
        // Arrange
        var tree = new SourceTreeStub()
            .WithModule("Shop")
            .With("src/Modules/CrestApps.OrchardCore.Shop/Migrations/OrderMigrations.cs", """
                namespace CrestApps.OrchardCore.Shop.Migrations;
                internal sealed class OrderMigrations : ShopMigration
                {
                    public async Task<int> CreateAsync()
                    {
                        ShellScope.AddDeferredTask(scope => { return 99; });

                        return 3;
                    }

                    public int UpdateFrom1() => 2;

                    public Task<int> UpdateFrom2Async() => Task.FromResult(3);
                }
                """)
            .With("src/Modules/CrestApps.OrchardCore.Shop/Migrations/ShopMigration.cs", """
                namespace CrestApps.OrchardCore.Shop.Migrations;
                internal abstract class ShopMigration : DataMigration;
                """);

        // Act
        var migration = Assert.Single(SideInventoryReader.Read(tree).Modules[Shop].Migrations);

        // Assert
        Assert.Equal("CrestApps.OrchardCore.Shop.Migrations.OrderMigrations", migration.ClassName);
        Assert.Equal(3, migration.LastVersion);
        Assert.Equal([1, 2], migration.UpdateSteps);
    }

    [Fact]
    public void Read_RecipeStepsAndPermissions_AreFoundInTheModuleAndItsLibraries()
    {
        // Arrange
        var tree = new SourceTreeStub()
            .WithModule("Shop")
            .With("src/Modules/CrestApps.OrchardCore.Shop/Recipes/OrdersStep.cs", """
                namespace CrestApps.OrchardCore.Shop.Recipes;
                internal sealed class OrdersStep : CatalogStep<Order>
                {
                    public const string Key = "Orders";

                    public OrdersStep(IStore store)
                        : base(Key, store)
                    {
                    }
                }
                """)
            .With("src/Core/CrestApps.OrchardCore.Core/Recipes/CatalogStep.cs", "public abstract class CatalogStep<T> : NamedRecipeStepHandler { }")
            .With("src/Core/CrestApps.OrchardCore.Shop.Core/ShopPermissions.cs", """
                public static class ShopPermissions
                {
                    public static readonly Permission ManageOrders = new("ManageOrders", "Manage orders");
                    public static readonly Permission ViewOrders = new Permission("ViewOrders", "View orders", [ManageOrders]);
                }
                """);

        // Act
        var module = SideInventoryReader.Read(tree).Modules[Shop];

        // Assert
        Assert.Equal(["Orders"], module.RecipeSteps);
        Assert.Equal(["ManageOrders", "ViewOrders"], module.Permissions);
    }

    [Theory]
    [InlineData("using CrestApps.OrchardCore.Shop.Models;", true)]
    [InlineData("var feature = \"CrestApps.OrchardCore.Shop\";", true)]
    [InlineData("var feature = ShopConstants.Features.Main;", true)]
    [InlineData("var feature = \"CrestApps.OrchardCore.Shop.Gifts\";", false)]
    [InlineData("var feature = \"OrchardCore.Shop\";", false)]
    [InlineData("var feature = OtherConstants.Features.Main;", false)]
    public void Read_ATest_NamesAModuleByItsNameOrAFeatureConstant(
        string code,
        bool expected)
    {
        // Arrange
        var tree = new SourceTreeStub()
            .WithModule("Shop")
            .WithModule("Shop.Gifts")
            .With("src/Modules/CrestApps.OrchardCore.Shop/ShopConstants.cs", "class ShopConstants { class Features { const string Main = \"CrestApps.OrchardCore.Shop\"; } }")
            .With("tests/CrestApps.OrchardCore.Shop.IntegrationTests/SomeTests.cs", "namespace CrestApps.OrchardCore.Shop.IntegrationTests; " + code);

        // Act
        var module = SideInventoryReader.Read(tree).Modules[Shop];

        // Assert
        Assert.Equal(expected ? [TestKind.Integration] : [], module.NamedBy);
    }
}
