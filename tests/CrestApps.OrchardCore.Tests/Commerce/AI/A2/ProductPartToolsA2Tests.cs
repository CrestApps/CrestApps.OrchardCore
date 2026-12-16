using CrestApps.OrchardCore.Downloads.AI;
using CrestApps.OrchardCore.Downloads.Models;
using CrestApps.OrchardCore.Inventory.AI;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Memberships.AI;
using CrestApps.OrchardCore.Memberships.Models;
using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.Shipping.AI;
using CrestApps.OrchardCore.Shipping.Models;
using CrestApps.OrchardCore.Subscriptions.AI;
using CrestApps.OrchardCore.Subscriptions.Core.Models;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Tests.Agent;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Models;
using OrchardCore.Recipes.Models;
using OrchardCore.Security;
using OrchardCore.Security.Permissions;
using OrchardCore.Security.Services;
using OrchardCore.Settings;
using OrchardCore.Setup.Services;

namespace CrestApps.OrchardCore.Tests.Commerce.AI.A2;

/// <summary>
/// The product part tools of commerce group A2 (issue #1412, M3): each needs a signed-in caller with <c>EditContent</c>
/// on the product, refuses a type without its part, applies the rules the part's editor applies, refuses what the editor
/// would silently drop, keeps the fields left out, and saves a draft through <c>ProductChangeService</c>.
/// </summary>
public sealed class ProductPartToolsA2Tests
{
    public static TheoryData<string, string> Tools => new()
    {
        { SetProductShippingDetailsTool.TheName, nameof(ShippingPart) },
        { SetProductStockTrackingTool.TheName, nameof(InventoryPart) },
        { SetProductDownloadLimitsTool.TheName, nameof(DigitalFilesPart) },
        { SetProductMembershipTool.TheName, nameof(MembershipPart) },
        { SetSubscriptionPlanEntitlementsTool.TheName, nameof(SubscriptionEntitlementPart) },
        { SetProductSiteSetupTool.TheName, nameof(TenantOnboardingPart) },
    };

    [Theory]
    [MemberData(nameof(Tools))]
    public async Task Tool_RefusesACallerWhoIsNotSignedIn(string toolName, string partName)
    {
        // Arrange
        var harness = new A2ProductHarness(partName);

        // Act
        var result = await InvokeAsync(toolName, Build(harness, signedIn: false), Arguments(toolName));

        // Assert
        Assert.Equal("You are not allowed to use this function.", result);
        Assert.Empty(harness.Actions);
    }

    [Theory]
    [MemberData(nameof(Tools))]
    public async Task Tool_RefusesACallerWhoCannotEditTheProduct(string toolName, string partName)
    {
        // Arrange
        var harness = new A2ProductHarness(partName);
        var services = Build(harness, authorize: (permission, resource) => permission.Name != "EditContent");

        // Act
        var result = await InvokeAsync(toolName, services, Arguments(toolName));

        // Assert
        Assert.Equal("You are not allowed to use this function.", result);
        Assert.Contains(services.GetRequiredService<FakeAuthorizationService>().Checks, check => check.Permission == "EditContent" && ReferenceEquals(check.Resource, harness.Product));
        Assert.Empty(harness.Actions);
    }

    [Theory]
    [MemberData(nameof(Tools))]
    public async Task Tool_RefusesATypeWithoutItsPart(string toolName, string partName)
    {
        // Arrange
        var harness = new A2ProductHarness();

        // Act
        var result = await InvokeAsync(toolName, Build(harness), Arguments(toolName));

        // Assert
        Assert.StartsWith("Nothing was changed", result, StringComparison.Ordinal);
        Assert.Contains("Add the part to the content type first.", result, StringComparison.Ordinal);
        Assert.Empty(harness.Actions);
        Assert.NotNull(partName);
    }

    [Fact]
    public async Task SetProductShippingDetails_SetsTheProductAndAVariant_AndKeepsWhatIsLeftOut()
    {
        // Arrange
        var harness = new A2ProductHarness(nameof(ShippingPart), nameof(ProductVariantsPart));
        WithVariants(harness.Product, "red", "blue");
        harness.Product.Alter<ShippingPart>(part =>
        {
            part.Length = 30;
            part.VariantWeights["blue"] = 2.5m;
        });

        // Act
        var json = AgentToolTestContext.ReadJson(await InvokeAsync(SetProductShippingDetailsTool.TheName, Build(harness), new()
        {
            ["contentItemId"] = "gadget",
            ["weight"] = 1.2m,
            ["shippingClass"] = "bulky",
            ["variants"] = new object[] { new { variantId = "red", weight = 1.5m, length = 10, width = 5, height = 4 } },
        }));

        // Assert
        var part = harness.Product.Get<ShippingPart>(nameof(ShippingPart));
        Assert.Equal(1.2m, part.Weight);
        Assert.Equal(30m, part.Length);
        Assert.Equal("Bulky", part.ShippingClass);
        Assert.Equal(1.5m, part.VariantWeights["red"]);
        Assert.Equal(2.5m, part.VariantWeights["blue"]);
        Assert.Equal(10m, part.VariantDimensions["red"].Length);
        Assert.Equal("kg", json.GetProperty("weightUnit").GetString());
        Assert.Equal("cm", json.GetProperty("sizeUnit").GetString());
        Assert.False(json.GetProperty("published").GetBoolean());
        Assert.Equal(["update", "saveDraft"], harness.Actions);
    }

    [Theory]
    [InlineData("weight", 2_000_000, "enter a weight from 0 to")]
    [InlineData("length", -1, "enter a length, width and height from 0 to")]
    public async Task SetProductShippingDetails_RefusesValuesOutOfRange(string name, int value, string expected)
    {
        // Arrange
        var harness = new A2ProductHarness(nameof(ShippingPart));

        // Act
        var result = await InvokeAsync(SetProductShippingDetailsTool.TheName, Build(harness), new() { ["contentItemId"] = "gadget", [name] = value });

        // Assert
        Assert.StartsWith("Nothing was changed", result, StringComparison.Ordinal);
        Assert.Contains(expected, result, StringComparison.Ordinal);
        Assert.Empty(harness.Actions);
    }

    [Fact]
    public async Task SetProductShippingDetails_RefusesAClassTheStoreDoesNotList_AnUnknownVariant_AndAPartialVariantSize()
    {
        // Arrange
        var harness = new A2ProductHarness(nameof(ShippingPart), nameof(ProductVariantsPart));
        WithVariants(harness.Product, "red");

        // Act
        var shippingClass = await InvokeAsync(SetProductShippingDetailsTool.TheName, Build(harness), new() { ["contentItemId"] = "gadget", ["shippingClass"] = "Fragile" });
        var unknown = await InvokeAsync(SetProductShippingDetailsTool.TheName, Build(harness), new()
        {
            ["contentItemId"] = "gadget",
            ["variants"] = new object[] { new { variantId = "green", weight = 1 } },
        });
        var partial = await InvokeAsync(SetProductShippingDetailsTool.TheName, Build(harness), new()
        {
            ["contentItemId"] = "gadget",
            ["variants"] = new object[] { new { variantId = "red", length = 10 } },
        });

        // Assert
        Assert.Contains("'Fragile' is not one of the store's shipping classes (Bulky)", shippingClass, StringComparison.Ordinal);
        Assert.Contains("the product has no variant 'green'", unknown, StringComparison.Ordinal);
        Assert.Contains("length, width and height together", partial, StringComparison.Ordinal);
        Assert.Empty(harness.Actions);
    }

    [Fact]
    public async Task SetProductStockTracking_SetsBackordersThresholdAndReleaseDay_AndClearsTheThreshold()
    {
        // Arrange
        var harness = new A2ProductHarness(nameof(InventoryPart));
        harness.Product.Alter<InventoryPart>(part => part.LowStockThreshold = 3);

        // Act
        var json = AgentToolTestContext.ReadJson(await InvokeAsync(SetProductStockTrackingTool.TheName, Build(harness), new()
        {
            ["contentItemId"] = "gadget",
            ["allowBackorder"] = true,
            ["lowStockThreshold"] = null,
            ["releaseDate"] = "2027-03-01",
        }));

        // Assert
        var part = harness.Product.Get<InventoryPart>(nameof(InventoryPart));
        Assert.True(part.TrackInventory);
        Assert.True(part.AllowBackorder);
        Assert.Null(part.LowStockThreshold);
        Assert.Equal(new DateTime(2027, 3, 1, 12, 0, 0, DateTimeKind.Utc), part.ReleaseDateUtc);
        Assert.Equal("2027-03-01", json.GetProperty("releaseDate").GetString());
        Assert.Equal(4, json.GetProperty("defaultLowStockThreshold").GetInt32());
        Assert.Equal(["update", "saveDraft"], harness.Actions);
    }

    [Theory]
    [InlineData("lowStockThreshold", -1, "can't be negative")]
    [InlineData("releaseDate", "next spring", "as yyyy-MM-dd")]
    public async Task SetProductStockTracking_RefusesWhatTheCardRefuses(string name, object value, string expected)
    {
        // Arrange
        var harness = new A2ProductHarness(nameof(InventoryPart));

        // Act
        var result = await InvokeAsync(SetProductStockTrackingTool.TheName, Build(harness), new() { ["contentItemId"] = "gadget", [name] = value });

        // Assert
        Assert.StartsWith("Nothing was changed", result, StringComparison.Ordinal);
        Assert.Contains(expected, result, StringComparison.Ordinal);
        Assert.Empty(harness.Actions);
    }

    [Fact]
    public async Task SetProductDownloadLimits_SetsTheLimit_PutsTheLifetimeBackToTheSite_AndKeepsTheFiles()
    {
        // Arrange
        var harness = new A2ProductHarness(nameof(DigitalFilesPart));
        harness.Product.Alter<DigitalFilesPart>(part =>
        {
            part.Files = [new DigitalFile { FileId = "file-1", FileName = "guide.pdf", Size = 10 }];
            part.LinkLifetimeDays = 7;
        });

        // Act
        var json = AgentToolTestContext.ReadJson(await InvokeAsync(SetProductDownloadLimitsTool.TheName, Build(harness), new()
        {
            ["contentItemId"] = "gadget",
            ["downloadLimit"] = 0,
            ["linkLifetimeDays"] = null,
        }));

        // Assert
        var part = harness.Product.Get<DigitalFilesPart>(nameof(DigitalFilesPart));
        Assert.Equal(0, part.DownloadLimit);
        Assert.Null(part.LinkLifetimeDays);
        Assert.Equal("file-1", Assert.Single(part.Files).FileId);
        Assert.Equal(1, json.GetProperty("files").GetInt32());
        Assert.Equal(30, json.GetProperty("siteLinkLifetimeDays").GetInt32());
    }

    [Theory]
    [InlineData("downloadLimit", 10_001, "from 0 to 10000")]
    [InlineData("linkLifetimeDays", 3651, "from 0 to 3650")]
    public async Task SetProductDownloadLimits_RefusesValuesOutOfRange(string name, int value, string expected)
    {
        // Arrange
        var harness = new A2ProductHarness(nameof(DigitalFilesPart));

        // Act
        var result = await InvokeAsync(SetProductDownloadLimitsTool.TheName, Build(harness), new() { ["contentItemId"] = "gadget", [name] = value });

        // Assert
        Assert.StartsWith("Nothing was changed", result, StringComparison.Ordinal);
        Assert.Contains(expected, result, StringComparison.Ordinal);
        Assert.Empty(harness.Actions);
    }

    [Fact]
    public async Task SetProductMembership_SetsTheRolesAsTheSiteWritesThem_AndTheDays()
    {
        // Arrange
        var harness = new A2ProductHarness(nameof(MembershipPart));

        // Act
        var json = AgentToolTestContext.ReadJson(await InvokeAsync(SetProductMembershipTool.TheName, Build(harness), new()
        {
            ["contentItemId"] = "gadget",
            ["roleNames"] = new[] { "gold member", "Gold Member" },
            ["durationDays"] = 0,
        }));

        // Assert
        var part = harness.Product.Get<MembershipPart>(nameof(MembershipPart));
        Assert.Equal(["Gold Member"], part.RoleNames);
        Assert.Equal(0, part.DurationDays);
        Assert.True(json.GetProperty("endless").GetBoolean());
    }

    [Theory]
    [InlineData("Administrator", "can't give the role 'Administrator'")]
    [InlineData("Authenticated", "can't give the role 'Authenticated'")]
    [InlineData("Platinum", "the site has no role 'Platinum'")]
    public async Task SetProductMembership_RefusesARoleTheCardWouldDrop(string role, string expected)
    {
        // Arrange
        var harness = new A2ProductHarness(nameof(MembershipPart));

        // Act
        var result = await InvokeAsync(SetProductMembershipTool.TheName, Build(harness), new() { ["contentItemId"] = "gadget", ["roleNames"] = new[] { "Gold Member", role } });

        // Assert
        Assert.StartsWith("Nothing was changed", result, StringComparison.Ordinal);
        Assert.Contains(expected, result, StringComparison.Ordinal);
        Assert.Empty(harness.Actions);
    }

    [Fact]
    public async Task SetProductMembership_RefusesNoRoleAndDaysOutOfRange()
    {
        // Arrange
        var harness = new A2ProductHarness(nameof(MembershipPart));

        // Act
        var none = await InvokeAsync(SetProductMembershipTool.TheName, Build(harness), new() { ["contentItemId"] = "gadget", ["roleNames"] = Array.Empty<string>() });
        var days = await InvokeAsync(SetProductMembershipTool.TheName, Build(harness), new() { ["contentItemId"] = "gadget", ["roleNames"] = new[] { "Gold Member" }, ["durationDays"] = 4000 });

        // Assert
        Assert.Equal("Nothing was changed: choose at least one role for members.", none);
        Assert.Contains("from 0 (the membership doesn't end) to 3650", days, StringComparison.Ordinal);
        Assert.Empty(harness.Actions);
    }

    [Fact]
    public async Task SetSubscriptionPlanEntitlements_ReplacesTheRoles_AndRefusesARoleTheSiteDoesNotHave()
    {
        // Arrange
        var harness = new A2ProductHarness(nameof(SubscriptionEntitlementPart));

        // Act
        var unknown = await InvokeAsync(SetSubscriptionPlanEntitlementsTool.TheName, Build(harness), new() { ["contentItemId"] = "gadget", ["roleNames"] = new[] { "Gold Member", "Platinum" } });
        var json = AgentToolTestContext.ReadJson(await InvokeAsync(SetSubscriptionPlanEntitlementsTool.TheName, Build(harness), new()
        {
            ["contentItemId"] = "gadget",
            ["roleNames"] = new[] { "gold member", "Editor" },
        }));

        // Assert
        Assert.StartsWith("Nothing was changed: the site has no role named 'Platinum'", unknown, StringComparison.Ordinal);
        Assert.Equal(["Gold Member", "Editor"], harness.Product.Get<SubscriptionEntitlementPart>(nameof(SubscriptionEntitlementPart)).RoleNames);
        Assert.Equal(2, json.GetProperty("roleNames").GetArrayLength());
        Assert.Equal(["update", "saveDraft"], harness.Actions);
    }

    [Theory]
    [InlineData("Administrator")]
    [InlineData("authenticated")]
    public async Task SetSubscriptionPlanEntitlements_RefusesTheSitesOwnRoles(string role)
    {
        // Arrange
        var harness = new A2ProductHarness(nameof(SubscriptionEntitlementPart));

        // Act
        var result = await InvokeAsync(SetSubscriptionPlanEntitlementsTool.TheName, Build(harness), new() { ["contentItemId"] = "gadget", ["roleNames"] = new[] { "Gold Member", role } });

        // Assert
        Assert.StartsWith("Nothing was changed: a plan can't give the role", result, StringComparison.Ordinal);
        Assert.Empty(harness.Actions);
    }

    [Fact]
    public async Task SetProductSiteSetup_SetsTheRecipeAndProfile_AndRefusesOnesThatDoNotExist()
    {
        // Arrange
        var harness = new A2ProductHarness(nameof(TenantOnboardingPart));

        // Act
        var recipe = await InvokeAsync(SetProductSiteSetupTool.TheName, Build(harness), new() { ["contentItemId"] = "gadget", ["recipeName"] = "Nope" });
        var profile = await InvokeAsync(SetProductSiteSetupTool.TheName, Build(harness), new() { ["contentItemId"] = "gadget", ["recipeName"] = "Blog", ["featureProfile"] = "nope" });
        var noRecipe = await InvokeAsync(SetProductSiteSetupTool.TheName, Build(harness), new() { ["contentItemId"] = "gadget" });
        var json = AgentToolTestContext.ReadJson(await InvokeAsync(SetProductSiteSetupTool.TheName, Build(harness), new()
        {
            ["contentItemId"] = "gadget",
            ["recipeName"] = "Blog",
            ["featureProfile"] = "basic",
        }));

        // Assert
        Assert.Contains("'Nope' is not a setup recipe. The setup recipes are: Blog (Blog site)", recipe, StringComparison.Ordinal);
        Assert.Contains("there is no feature profile 'nope'", profile, StringComparison.Ordinal);
        Assert.StartsWith("Nothing was changed: a site plan needs a setup recipe.", noRecipe, StringComparison.Ordinal);
        var part = harness.Product.Get<TenantOnboardingPart>(nameof(TenantOnboardingPart));
        Assert.Equal("Blog", part.RecipeName);
        Assert.Equal("basic", part.FeatureProfile);
        Assert.Equal("Blog site", json.GetProperty("recipe").GetString());
    }

    [Fact]
    public async Task SetProductSiteSetup_RefusesAFeatureProfileWhileFeatureProfilesAreOff()
    {
        // Arrange
        var harness = new A2ProductHarness(nameof(TenantOnboardingPart));

        // Act
        var result = await InvokeAsync(SetProductSiteSetupTool.TheName, Build(harness, featureProfiles: false), new() { ["contentItemId"] = "gadget", ["recipeName"] = "Blog", ["featureProfile"] = "basic" });

        // Assert
        Assert.Equal("Nothing was changed: feature profiles can only be set while the Feature Profiles feature is on.", result);
        Assert.Empty(harness.Actions);
    }

    private static void WithVariants(ContentItem product, params string[] variantIds)
        => product.Alter<ProductVariantsPart>(part =>
        {
            part.Options = [new ProductOption { Name = "Color", Values = [.. variantIds] }];
            part.Variants = [.. variantIds.Select(id => new ProductVariant { VariantId = id, Options = new(StringComparer.OrdinalIgnoreCase) { ["Color"] = id } })];
        });

    private static Dictionary<string, object> Arguments(string toolName)
        => toolName switch
        {
            SetProductMembershipTool.TheName or SetSubscriptionPlanEntitlementsTool.TheName => new() { ["contentItemId"] = "gadget", ["roleNames"] = new[] { "Gold Member" } },
            SetProductSiteSetupTool.TheName => new() { ["contentItemId"] = "gadget", ["recipeName"] = "Blog" },
            _ => new() { ["contentItemId"] = "gadget" },
        };

    private static ServiceProvider Build(A2ProductHarness harness, bool signedIn = true, Func<Permission, object, bool> authorize = null, bool featureProfiles = true)
        => harness.Build(signedIn, authorize, services =>
        {
            var site = new Mock<ISite>();
            site.Setup(value => value.GetOrCreate<ShippingSettings>()).Returns(new ShippingSettings { ShippingClasses = ["Bulky"] });
            site.Setup(value => value.GetOrCreate<InventorySettings>()).Returns(new InventorySettings { DefaultLowStockThreshold = 4 });
            site.Setup(value => value.GetOrCreate<DownloadSettings>()).Returns(new DownloadSettings());
            var siteService = new Mock<ISiteService>();
            siteService.Setup(value => value.GetSiteSettingsAsync()).ReturnsAsync(site.Object);
            services.AddSingleton(siteService.Object);

            var roles = new Mock<IRoleService>();
            string[] names = ["Administrator", "Anonymous", "Authenticated", "Editor", "Gold Member"];
            roles.Setup(value => value.GetRolesAsync()).ReturnsAsync(names.Select(name => Mock.Of<IRole>(role => role.RoleName == name)).ToList());
            roles.Setup(value => value.IsSystemRoleAsync(It.IsAny<string>())).ReturnsAsync((string name) => name is "Administrator" or "Anonymous" or "Authenticated");
            services.AddSingleton(roles.Object);

            var setup = new Mock<ISetupService>();
            setup.Setup(value => value.GetSetupRecipesAsync()).ReturnsAsync([new RecipeDescriptor { Name = "Blog", DisplayName = "Blog site" }]);
            services.AddSingleton(setup.Object);

            if (featureProfiles)
            {
                var profiles = new Mock<IFeatureProfilesService>();
                profiles.Setup(value => value.GetFeatureProfilesAsync()).ReturnsAsync(new Dictionary<string, FeatureProfile>
                {
                    ["basic"] = new FeatureProfile { Id = "basic", Name = "Basic" },
                });
                services.AddSingleton(profiles.Object);
            }
        });

    private static Task<string> InvokeAsync(string toolName, IServiceProvider services, Dictionary<string, object> arguments)
    {
        AIFunction tool = toolName switch
        {
            SetProductShippingDetailsTool.TheName => new SetProductShippingDetailsTool(),
            SetProductStockTrackingTool.TheName => new SetProductStockTrackingTool(),
            SetProductDownloadLimitsTool.TheName => new SetProductDownloadLimitsTool(),
            SetProductMembershipTool.TheName => new SetProductMembershipTool(),
            SetSubscriptionPlanEntitlementsTool.TheName => new SetSubscriptionPlanEntitlementsTool(),
            _ => new SetProductSiteSetupTool(),
        };

        return AgentToolTestContext.InvokeAsync(tool, services, arguments);
    }
}
