using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.Taxation.AI;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Handlers;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.Contents;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Taxation.AI;

/// <summary>
/// setProductTaxCategory writes a product's Taxation part as the product editor does: with Edit content on the product,
/// in a draft, only a category that exists, and only the fields the product type's Taxation part settings let a product
/// set.
/// </summary>
public sealed class SetProductTaxCategoryToolTests
{
    [Fact]
    public async Task SetsTheCategory_InADraft_AndKeepsWhatWasNotGiven()
    {
        // Arrange
        var product = NewProduct();
        await using var services = await BuildAsync(product, new JsonObject());

        // Act
        var answer = await AgentToolTestContext.InvokeAsync(new SetProductTaxCategoryTool(), services, new() { ["contentItemId"] = "gadget", ["taxCategoryCode"] = "FOOD" });

        // Assert
        var part = product.Get<TaxationPart>(nameof(TaxationPart));

        Assert.Equal("FOOD", JsonElement.Parse(answer).GetProperty("taxCategoryCode").GetString());
        Assert.Equal(("FOOD", false, "TJ-1"), (part.TaxCategoryCode, part.Taxable, part.ExternalTaxCode));
    }

    [Fact]
    public async Task RefusesAnUnknownCategory_AndAFieldTheTypeDoesNotLetAProductSet()
    {
        // Arrange
        var product = NewProduct();
        await using var services = await BuildAsync(product, new JsonObject { ["TaxationPartSettings"] = new JsonObject { ["ShowExternalTaxCode"] = false } });

        // Act
        var unknown = await AgentToolTestContext.InvokeAsync(new SetProductTaxCategoryTool(), services, new() { ["contentItemId"] = "gadget", ["taxCategoryCode"] = "NOPE" });
        var external = await AgentToolTestContext.InvokeAsync(new SetProductTaxCategoryTool(), services, new() { ["contentItemId"] = "gadget", ["externalTaxCode"] = "TJ-2" });

        // Assert
        Assert.StartsWith("Nothing was changed: no tax category has the code 'NOPE'", unknown);
        Assert.StartsWith("Nothing was changed: products of the type 'Gadget' have no external tax code", external);
        Assert.Equal("GENERAL", product.Get<TaxationPart>(nameof(TaxationPart)).TaxCategoryCode);
    }

    [Fact]
    public async Task IsRefused_WithoutEditContent()
    {
        // Arrange
        var product = NewProduct();
        await using var services = await BuildAsync(product, new JsonObject(), authorize: (permission, _) => permission.Name != CommonPermissions.EditContent.Name);

        // Act
        var answer = await AgentToolTestContext.InvokeAsync(new SetProductTaxCategoryTool(), services, new() { ["contentItemId"] = "gadget", ["taxable"] = true });

        // Assert
        Assert.Equal(TaxationAIToolBase.NotAllowedMessage, answer);
        Assert.False(product.Get<TaxationPart>(nameof(TaxationPart)).Taxable);
    }

    private static ContentItem NewProduct()
    {
        var product = new ContentItem
        {
            ContentItemId = "gadget",
            ContentItemVersionId = "gadget-v1",
            ContentType = "Gadget",
            DisplayText = "Gadget",
            Latest = true,
        };

        product.Weld(new ProductPart { Price = 10, Currency = "USD", Sku = "GAD-1" });
        product.Weld(new TaxationPart { Taxable = false, TaxCategoryCode = "GENERAL", ExternalTaxCode = "TJ-1" });

        return product;
    }

    private static async Task<ServiceProvider> BuildAsync(ContentItem product, JsonObject taxationSettings, Func<global::OrchardCore.Security.Permissions.Permission, object, bool> authorize = null)
    {
        var services = AgentToolTestContext.CreateServices(authorize: authorize);
        var type = new ContentTypeDefinition("Gadget", "Gadget",
        [
            new ContentTypePartDefinition(nameof(ProductPart), new ContentPartDefinition(nameof(ProductPart), [], []), []),
            new ContentTypePartDefinition(nameof(TaxationPart), new ContentPartDefinition(nameof(TaxationPart), [], []), taxationSettings),
        ], new JsonObject { ["ContentTypeSettings"] = new JsonObject { ["Versionable"] = true } });

        var definitions = new Mock<IContentDefinitionManager>();
        definitions.Setup(manager => manager.GetTypeDefinitionAsync("Gadget")).ReturnsAsync(type);
        definitions.Setup(manager => manager.ListTypeDefinitionsAsync()).ReturnsAsync([type]);
        services.AddSingleton(definitions.Object);

        var contentManager = new Mock<IContentManager>();
        contentManager.Setup(manager => manager.GetAsync("gadget", It.IsAny<VersionOptions>())).ReturnsAsync((string _, VersionOptions options) => options.IsPublished && !product.Published ? null : product);
        contentManager.Setup(manager => manager.GetAsync("gadget")).ReturnsAsync(product);
        contentManager.Setup(manager => manager.ValidateAsync(It.IsAny<ContentItem>())).ReturnsAsync(new ContentValidateResult());
        contentManager.Setup(manager => manager.UpdateAsync(It.IsAny<ContentItem>())).Returns(Task.CompletedTask);
        contentManager.Setup(manager => manager.SaveDraftAsync(It.IsAny<ContentItem>())).Returns(Task.CompletedTask);
        contentManager.Setup(manager => manager.PublishAsync(It.IsAny<ContentItem>())).ReturnsAsync(true);
        services.AddSingleton(contentManager.Object);
        services.AddSingleton(Mock.Of<IClock>(clock => clock.UtcNow == new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc)));

        var categories = new InMemoryNamedCatalog<TaxCategory>();
        await categories.CreateAsync(new TaxCategory { ItemId = "c1", Name = "Food", Code = "FOOD" }, TestContext.Current.CancellationToken);
        await categories.CreateAsync(new TaxCategory { ItemId = "c2", Name = "General", Code = "GENERAL" }, TestContext.Current.CancellationToken);
        services.AddSingleton<INamedCatalog<TaxCategory>>(categories);

        return services.BuildServiceProvider();
    }
}
