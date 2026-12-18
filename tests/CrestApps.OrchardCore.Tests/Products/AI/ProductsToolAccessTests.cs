using System.Security.Claims;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Products.AI;
using CrestApps.OrchardCore.Products.AI.Access;
using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.Products.Services;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.AI.Access;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tests.Products.AI;

/// <summary>
/// Who may call the tools that change a product: they ask for what the product's editor asks for, on the latest version
/// of the product.
/// </summary>
public sealed class ProductsToolAccessTests
{
    private const string ProductId = "mug";

    private readonly ContentItem _latest = new() { ContentItemId = ProductId, ContentItemVersionId = "v2", ContentType = "Product", Latest = true };

    private ContentItem _published = new() { ContentItemId = ProductId, ContentItemVersionId = "v1", ContentType = "Product", Published = true };

    /// <summary>
    /// The tools that change a product.
    /// </summary>
    public static TheoryData<string> EditTools => new()
    {
        SaveProductVariantsTool.TheName,
        UpdateProductPricingTool.TheName,
    };

    [Theory]
    [MemberData(nameof(EditTools))]
    public async Task ADraft_NeedsThePermissionToEditTheLatestVersion(string toolName)
    {
        // Arrange
        using var services = CreateServices();

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(toolName, services, Arguments());

        // Assert
        Assert.True(decision.IsAllowed);
        AssertChecked(services, ("EditContent", _latest));
    }

    [Theory]
    [MemberData(nameof(EditTools))]
    public async Task PublishingTheChange_NeedsThePermissionToPublishToo(string toolName)
    {
        foreach (var publish in new object[] { true, "true" })
        {
            // Arrange
            var arguments = Arguments();
            arguments["publish"] = publish;

            using var allowed = CreateServices();
            using var refused = CreateServices((permission, _) => permission.Name != "PublishContent");

            // Act
            var decision = await AIToolAccessTestServices.DecideAsync(toolName, allowed, arguments);
            var refusal = await AIToolAccessTestServices.DecideAsync(toolName, refused, arguments);

            // Assert
            Assert.True(decision.IsAllowed);
            AssertChecked(allowed, ("EditContent", _latest), ("PublishContent", _latest));
            Assert.False(refusal.IsAllowed);
            Assert.Contains("Leave publish out", refusal.Reason, StringComparison.Ordinal);
        }
    }

    [Theory]
    [MemberData(nameof(EditTools))]
    public async Task AProductThatWasNeverPublished_StaysADraft_AndNeedsNoPermissionToPublish(string toolName)
    {
        // Arrange
        _published = null;

        using var services = CreateServices((permission, _) => permission.Name != "PublishContent");
        var arguments = Arguments();
        arguments["publish"] = true;

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(toolName, services, arguments);

        // Assert
        Assert.True(decision.IsAllowed);
    }

    [Theory]
    [MemberData(nameof(EditTools))]
    public async Task TheRule_RefusesAProduct_OutsideTheOnesTheCallerMayEdit(string toolName)
    {
        // Arrange
        using var services = CreateServices((_, resource) => resource is ContentItem { ContentItemId: "shirt" });

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(toolName, services, Arguments());

        // Assert
        Assert.False(decision.IsAllowed);
    }

    [Theory]
    [MemberData(nameof(EditTools))]
    public async Task TheRule_AnswersTheSame_ForAProductThatDoesNotExist_AnItemThatIsNoProduct_AndOneTheCallerMayNotChange(string toolName)
    {
        // Arrange
        using var allowed = CreateServices();
        using var refused = CreateServices((_, _) => false);

        // Act
        var notAllowed = await AIToolAccessTestServices.DecideAsync(toolName, refused, Arguments());
        var missing = await AIToolAccessTestServices.DecideAsync(toolName, allowed, Arguments("nothing"));
        var page = await AIToolAccessTestServices.DecideAsync(toolName, allowed, Arguments("page-1"));

        // Assert
        Assert.False(notAllowed.IsAllowed);
        Assert.False(missing.IsAllowed);
        Assert.False(page.IsAllowed);
        Assert.Equal(notAllowed.Reason.Replace(ProductId, "nothing", StringComparison.Ordinal), missing.Reason);
        Assert.Equal(notAllowed.Reason.Replace(ProductId, "page-1", StringComparison.Ordinal), page.Reason);
    }

    [Theory]
    [MemberData(nameof(EditTools))]
    public async Task TheRule_SaysThatTheProductIsMissing_WhenTheCallNamesNone(string toolName)
    {
        // Arrange
        using var services = CreateServices();

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(toolName, services);

        // Assert
        Assert.False(decision.IsAllowed);
        Assert.StartsWith("The contentItemId argument is required.", decision.Reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("EditOwn_Product", true)]
    [InlineData("EditOwn_Page", false)]
    public async Task AUserWhoMayOnlyEditTheirOwnProducts_MayPickTheTools(string held, bool expected)
    {
        // Arrange
        using var services = CreateServices((permission, _) => permission.Name == held);
        var policy = ActivatorUtilities.CreateInstance<EditProductPolicy>(services);

        // Act & Assert
        Assert.Equal(expected, await policy.CanOfferAsync(new ClaimsPrincipal(new ClaimsIdentity("test"))));
    }

    private static Dictionary<string, object> Arguments(string contentItemId = ProductId)
        => new() { ["contentItemId"] = contentItemId };

    private static void AssertChecked(IServiceProvider services, params (string Permission, object Resource)[] expected)
        => Assert.Equal(expected, services.GetRequiredService<FakeAuthorizationService>().Checks.ToArray());

    [Theory]
    [InlineData(null, "Product", true)]
    [InlineData(null, "Page", false)]
    [InlineData("Product", "Product", true)]
    [InlineData("Product", "Page", false)]
    [InlineData("Page", "Product", true)]
    public async Task ListingProducts_NeedsToViewTheProductsOfEachTypeItLists(string contentType, string viewable, bool expected)
    {
        // Arrange: a type that is no product lists nothing.
        using var services = CreateServices((permission, resource) => permission.Name == "ListContent" ||
            (permission.Name == "ViewContent" && (resource as ContentItem)?.ContentType == viewable));
        var arguments = contentType is null ? [] : new Dictionary<string, object> { ["contentType"] = contentType };

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(ListProductsTool.TheName, services, arguments);

        // Assert
        Assert.Equal(expected, decision.IsAllowed);
    }

    private ServiceProvider CreateServices(Func<Permission, object, bool> authorize = null)
    {
        var contentManager = new Mock<IContentManager>();
        contentManager.Setup(manager => manager.GetAsync(ProductId, VersionOptions.Latest)).ReturnsAsync(_latest);
        contentManager.Setup(manager => manager.GetAsync(ProductId, VersionOptions.Published)).ReturnsAsync(_published);
        contentManager.Setup(manager => manager.GetAsync("page-1", It.IsAny<VersionOptions>())).ReturnsAsync(new ContentItem { ContentItemId = "page-1", ContentType = "Page", Latest = true, Published = true });

        var part = new ContentPartDefinition(nameof(ProductPart), [], new JsonObject());
        var product = new ContentTypeDefinition("Product", "Product", [new ContentTypePartDefinition(nameof(ProductPart), part, new JsonObject())], new JsonObject());
        var page = new ContentTypeDefinition("Page", "Page");

        var definitions = new Mock<IContentDefinitionManager>();
        definitions.Setup(manager => manager.GetTypeDefinitionAsync("Product")).ReturnsAsync(product);
        definitions.Setup(manager => manager.GetTypeDefinitionAsync("Page")).ReturnsAsync(page);
        definitions.Setup(manager => manager.ListTypeDefinitionsAsync()).ReturnsAsync([page, product]);

        var services = AgentToolTestContext.CreateServices(authorize: authorize);

        services.AddSingleton(contentManager.Object);
        services.AddSingleton(definitions.Object);
        services.AddSingleton<ProductContentTypes>();

        return services.BuildServiceProvider();
    }
}
