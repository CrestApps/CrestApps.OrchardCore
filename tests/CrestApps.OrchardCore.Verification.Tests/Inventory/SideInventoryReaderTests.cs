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
                    public static Permission ExportOrders => new($"Export{Kind}", "Export orders");
                    public static Permission PrintOrders { get; } = new(nameof(PrintOrders), "Print orders");
                    public static readonly PermissionTemplate ViewOrdersOfStore = new("ViewOrders_{0}", "View the orders of a store");
                    private const string Kind = "Orders";
                }
                """);

        // Act
        var module = SideInventoryReader.Read(tree).Modules[Shop];

        // Assert
        Assert.Equal(["Orders"], module.RecipeSteps);
        Assert.Equal(["ExportOrders", "ManageOrders", "PrintOrders", "ViewOrders", "ViewOrders_{0}"], module.Permissions);
    }

    [Theory]
    [InlineData("using CrestApps.OrchardCore.Shop.Controllers;", true)]
    [InlineData("var feature = \"CrestApps.OrchardCore.Shop\";", true)]
    [InlineData("var feature = ShopConstants.Features.Main;", true)]
    [InlineData("var feature = \"CrestApps.OrchardCore.Shop.Gifts\";", false)]
    [InlineData("var feature = \"OrchardCore.Shop\";", false)]
    [InlineData("var feature = OtherConstants.Features.Main;", false)]
    [InlineData("var feature = OtherPermissions.Features.Main;", false)]
    [InlineData("using CrestApps.OrchardCore.Shop.Shared;", false)]
    [InlineData("using CrestApps.OrchardCore.Shop.Models.Carts;", true)]
    [InlineData("using CrestApps.OrchardCore.Shop.Vouchers;", false)]
    [InlineData("var feature = \"CrestApps.OrchardCore.Shop.Vouchers\";", true)]
    [InlineData("var project = \"CrestApps.OrchardCore.Shop.csproj\";", true)]
    [InlineData("var order = new CrestApps.OrchardCore.Shop.Shared.Order();", false)]
    public void Read_ATest_NamesAModuleByItsNameOrAFeatureConstant(
        string code,
        bool expected)
    {
        // Arrange
        var tree = new SourceTreeStub()
            .With("src/Modules/CrestApps.OrchardCore.Shop/Manifest.cs", "[assembly: Feature(Id = \"CrestApps.OrchardCore.Shop\")][assembly: Feature(Id = \"CrestApps.OrchardCore.Shop.Vouchers\")]")
            .WithModule("Shop.Gifts")
            .With("src/Abstractions/CrestApps.OrchardCore.Abstractions/A.cs", "namespace CrestApps.OrchardCore; class A;")
            .With("src/Abstractions/CrestApps.OrchardCore.Shop.Abstractions/Voucher.cs", "namespace CrestApps.OrchardCore.Shop.Vouchers; class Voucher;")
            .With("src/Modules/CrestApps.OrchardCore.Shop/Models/Carts/Basket.cs", "namespace CrestApps.OrchardCore.Shop.Models.Carts; class Basket;")
            .With("src/Modules/CrestApps.OrchardCore.Shop/ShopConstants.cs", "class ShopConstants { class Features { const string Main = \"CrestApps.OrchardCore.Shop\"; } }")
            .With("src/Modules/CrestApps.OrchardCore.Shop/ShopPermissions.cs", "class ShopPermissions { class Features { const string Main = \"CrestApps.OrchardCore.Shop\"; } }")
            .With("src/Modules/CrestApps.OrchardCore.Shop/Models/Cart.cs", "namespace CrestApps.OrchardCore.Shop.Controllers; class Cart;")
            .With("src/Abstractions/CrestApps.OrchardCore.Shop.Abstractions/Shared/Order.cs", "namespace CrestApps.OrchardCore.Shop.Shared; class Order;")
            .With("src/Abstractions/CrestApps.OrchardCore.Shop.Abstractions/Models/Line.cs", "namespace CrestApps.OrchardCore.Shop.Models; class Line;")
            .With("tests/CrestApps.OrchardCore.Shop.IntegrationTests/SomeTests.cs", "namespace CrestApps.OrchardCore.Shop.IntegrationTests; " + code);

        // Act
        var module = SideInventoryReader.Read(tree).Modules[Shop];

        // Assert
        Assert.Equal(expected ? [TestKind.Integration] : [], module.NamedBy);
    }

    [Theory]
    [InlineData("CrestApps.OrchardCore.Tests", TestKind.Unit)]
    [InlineData("CrestApps.OrchardCore.Shop.IntegrationTests", TestKind.Integration)]
    [InlineData("CrestApps.OrchardCore.ContactCenter.FeatureActivationTests", TestKind.Activation)]
    [InlineData("CrestApps.OrchardCore.ContactCenter.DistributedTests", TestKind.Distributed)]
    [InlineData("CrestApps.OrchardCore.PlaywrightTests", TestKind.Browser)]
    [InlineData("CrestApps.OrchardCore.Testing.Playwright", null)]
    public void Find_TellsTheKindOfATestProjectByItsName(
        string project,
        object expected)
    {
        Assert.Equal((TestKind?)expected, TestProjectKinds.Find(project));
    }

    [Theory]
    [InlineData("[\"A\", \"B\"]")]
    [InlineData("new[] { \"A\", \"B\" }")]
    [InlineData("new string[] { \"A\", \"B\" }")]
    public void Read_TheDependenciesOfAFeature_AreReadInEveryForm(string dependencies)
    {
        // Arrange
        var tree = new SourceTreeStub()
            .With("src/Modules/CrestApps.OrchardCore.Shop/Manifest.cs", $"[assembly: Feature(Id = \"Shop\", Dependencies = {dependencies})]");

        // Act
        var feature = Assert.Single(SideInventoryReader.Read(tree).Modules[Shop].Features);

        // Assert
        Assert.Equal(["A", "B"], feature.Dependencies);
    }

    [Fact]
    public void Read_AFeatureIdThatBeginsWithAnotherModule_NamesTheModuleThatDeclaresIt()
    {
        // Arrange
        var tree = new SourceTreeStub()
            .WithModule("Workforce")
            .With("src/Modules/CrestApps.OrchardCore.Workforce.Calls/Manifest.cs", "[assembly: Feature(Id = \"CrestApps.OrchardCore.Workforce.Adherence\")]")
            .With("tests/CrestApps.OrchardCore.Tests/SomeTests.cs", "var feature = \"CrestApps.OrchardCore.Workforce.Adherence\";");

        // Act
        var modules = SideInventoryReader.Read(tree).Modules;

        // Assert
        Assert.Equal([TestKind.Unit], modules["CrestApps.OrchardCore.Workforce.Calls"].NamedBy);
        Assert.Empty(modules["CrestApps.OrchardCore.Workforce"].NamedBy);
    }

    [Fact]
    public void Read_ATestOfASharedLibrary_NamesTheLibraryAndNotAModulesOwnLibrary()
    {
        // Arrange
        var tree = new SourceTreeStub()
            .WithModule("Shop")
            .With("src/Core/CrestApps.OrchardCore.Core/A.cs", "class A;")
            .With("src/Core/CrestApps.OrchardCore.Shop.Core/B.cs", "class B;")
            .With("tests/CrestApps.OrchardCore.Tests/SomeTests.cs", "using CrestApps.OrchardCore.Core.Services; using CrestApps.OrchardCore.Shop.Core;");

        // Act
        var side = SideInventoryReader.Read(tree);

        // Assert
        Assert.Equal([TestKind.Unit], Assert.Single(side.Libraries).Value.NamedBy);
        Assert.Empty(side.Modules[Shop].NamedBy);
    }

    [Fact]
    public void Read_PublicTypes_LeavesOutWhatOtherAssembliesCannotSee()
    {
        // Arrange
        var tree = new SourceTreeStub()
            .WithModule("Shop")
            .With("src/Core/CrestApps.OrchardCore.Shop.Core/Types.cs", """
                namespace N;
                public class Order { public enum State { } class Hidden { } }
                public class Order<T>;
                public delegate void Paid();
                internal class Cart { public class Line { } }
                class Basket;
                """);

        // Act
        var module = SideInventoryReader.Read(tree).Modules[Shop];

        // Assert
        Assert.Equal(["N.Order", "N.Order.State", "N.Order`1", "N.Paid"], module.PublicTypes);
    }

    [Theory]
    [InlineData("int Create() => 3;", 3)]
    [InlineData("int Create() => 1; int UpdateFrom4() => Next();", 5)]
    [InlineData("int Create() { int Other() { return 9; } return 3; }", 3)]
    [InlineData("async Task<int> CreateAsync() { await Task.Yield(); return await IsNewAsync() ? 1 : 0; }", 1)]
    [InlineData("int Create() { return _kind switch { 1 => 2, _ => (4) }; }", 4)]
    [InlineData("Task<int> CreateAsync() => Task.FromResult(_isNew ? 5 : 2);", 5)]
    public void Read_Migrations_FindsTheLastVersionOfAChoice(
        string step,
        int expected)
    {
        // Arrange
        var tree = new SourceTreeStub()
            .WithModule("Shop")
            .With("src/Modules/CrestApps.OrchardCore.Shop/OrderMigrations.cs", $"class OrderMigrations : DataMigration {{ {step} }}");

        // Act
        var migration = Assert.Single(SideInventoryReader.Read(tree).Modules[Shop].Migrations);

        // Assert
        Assert.Equal(expected, migration.LastVersion);
    }

    [Fact]
    public void Read_AMigrationThatInheritsItsSteps_HasThem()
    {
        // Arrange
        var tree = new SourceTreeStub()
            .WithModule("Shop")
            .With("src/Modules/CrestApps.OrchardCore.Shop/OrderMigrations.cs", "sealed class OrderMigrations : StepsMigration;")
            .With("src/Core/CrestApps.OrchardCore.Core/StepsMigration.cs", "abstract class StepsMigration : DataMigration { int Create() => 2; int UpdateFrom1() => 2; }");

        // Act
        var migration = Assert.Single(SideInventoryReader.Read(tree).Modules[Shop].Migrations);

        // Assert
        Assert.Equal(2, migration.LastVersion);
        Assert.Equal([1], migration.UpdateSteps);
    }

    [Fact]
    public void Read_ARecipeStepWithAPrimaryConstructor_HasItsName()
    {
        // Arrange
        var tree = new SourceTreeStub()
            .WithModule("Shop")
            .With("src/Modules/CrestApps.OrchardCore.Shop/OrdersStep.cs", "sealed class OrdersStep(IStore store) : NamedRecipeStepHandler(\"Orders\");");

        // Act and assert
        Assert.Equal(["Orders"], SideInventoryReader.Read(tree).Modules[Shop].RecipeSteps);
    }

    [Fact]
    public void Read_ConstantsOfTheSameNameInNestedNamespaces_TakesTheClosest()
    {
        // Arrange
        var tree = new SourceTreeStub()
            .WithModule("Shop")
            .With("src/Modules/CrestApps.OrchardCore.Shop/A.cs", "namespace N; class Names { const string Step = \"Outer\"; }")
            .With("src/Modules/CrestApps.OrchardCore.Shop/B.cs", "namespace N.Inner; class Names { const string Step = \"Inner\"; }")
            .With("src/Modules/CrestApps.OrchardCore.Shop/C.cs", "namespace N.Inner; class OrdersStep() : NamedRecipeStepHandler(Names.Step);");

        // Act
        var module = SideInventoryReader.Read(tree).Modules[Shop];

        // Assert
        Assert.Equal(["Inner"], module.RecipeSteps);
    }

    [Fact]
    public void Read_AMigrationInTwoFiles_IsOneClassWithTheStepsOfBoth()
    {
        // Arrange
        var tree = new SourceTreeStub()
            .WithModule("Shop")
            .With("src/Modules/CrestApps.OrchardCore.Shop/A.cs", "partial class OrderMigrations : DataMigration { int Create() => 1; }")
            .With("src/Modules/CrestApps.OrchardCore.Shop/B.cs", "partial class OrderMigrations : DataMigration { int UpdateFrom1() => 2; }");

        // Act
        var migration = Assert.Single(SideInventoryReader.Read(tree).Modules[Shop].Migrations);

        // Assert
        Assert.Equal(2, migration.LastVersion);
        Assert.Equal([1], migration.UpdateSteps);
    }

    [Fact]
    public void Read_ATheme_IsAModule()
    {
        // Arrange
        var tree = new SourceTreeStub()
            .With("src/Themes/CrestApps.OrchardCore.ShopTheme/Manifest.cs", "[assembly: Theme(Name = \"Shop\")]")
            .With("tests/CrestApps.OrchardCore.PlaywrightTests/A.cs", "using CrestApps.OrchardCore.ShopTheme;")
            .With("tests/CrestApps.OrchardCore.PlaywrightTests/B.cs", "using CrestApps.OrchardCore.ShopTheme;");

        // Act
        var side = SideInventoryReader.Read(tree);

        // Assert
        Assert.Empty(side.Libraries);

        var theme = Assert.Single(side.Modules).Value;
        Assert.Equal([TestKind.Browser], theme.NamedBy);
        Assert.Equal("CrestApps.OrchardCore.ShopTheme", Assert.Single(theme.Features).Id);
    }
}
