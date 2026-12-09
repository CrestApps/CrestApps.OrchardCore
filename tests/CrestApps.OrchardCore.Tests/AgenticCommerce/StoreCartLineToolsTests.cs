using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AgenticCommerce;
using CrestApps.OrchardCore.AgenticCommerce.AI;
using CrestApps.OrchardCore.AgenticCommerce.Core.Services;
using CrestApps.OrchardCore.AI.Core.Models;
using CrestApps.OrchardCore.Carts.Core.Models;
using CrestApps.OrchardCore.Carts.Core.Services;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using Moq;

namespace CrestApps.OrchardCore.Tests.AgenticCommerce;

/// <summary>
/// <c>updateStoreCartLine</c> changes or removes a line of the caller's own cart through the cart's own quantity rules,
/// finds a line only in that cart, and is safe for anonymous visitors; <c>addToStoreCart</c> passes a price option,
/// add-ons and details to the cart, whose rules decide; the cart lists each line's id.
/// </summary>
public sealed class StoreCartLineToolsTests
{
    private readonly Mock<ICartService> _carts = new();

    private readonly Cart _cart = new()
    {
        ItemId = "cart-1",
        Lines =
        [
            new CartLine { LineId = "line-1", ContentItemId = "product-1", VariantId = "variant-1", Quantity = 3 },
        ],
    };

    [Fact]
    public void TheStartup_RegistersUpdateStoreCartLine_AsSelectable_AndAnonymousSafe()
    {
        // Arrange
        var services = new ServiceCollection();

        // Act
        new StoreCartLineAIToolsStartup(new PassThroughStringLocalizer<StoreCartLineAIToolsStartup>()).ConfigureServices(services);

        // Assert
        using var provider = services.BuildServiceProvider();
        var tool = provider.GetRequiredService<IOptions<AIToolDefinitionOptions>>().Value.Tools[UpdateStoreCartLineTool.ToolName];

        Assert.True(tool.IsSelectable());
        Assert.False(tool.RequiresApproval);
        Assert.True(provider.GetRequiredService<IOptions<AnonymousAIToolOptions>>().Value.IsSafe(UpdateStoreCartLineTool.ToolName));
    }

    [Fact]
    public async Task UpdateStoreCartLine_ChangesTheQuantity_OfTheCallersOwnLine()
    {
        // Arrange
        _carts.Setup(carts => carts.UpdateQuantityAsync("line-1", 5, It.IsAny<CancellationToken>()))
            .Callback(() => _cart.Lines[0].Quantity = 5)
            .ReturnsAsync(() => CartResult.Success(_cart, null));

        // Act
        var json = JsonNode.Parse(await InvokeAsync(new UpdateStoreCartLineTool(), new() { ["lineId"] = "line-1", ["quantity"] = 5 }));

        // Assert
        Assert.Equal(5, json["items"][0]["quantity"].GetValue<int>());
        Assert.Equal("line-1", json["items"][0]["line_id"].GetValue<string>());
        _carts.Verify(carts => carts.UpdateQuantityAsync("line-1", 5, It.IsAny<CancellationToken>()), Times.Once());
    }

    [Fact]
    public async Task UpdateStoreCartLine_WithZero_RemovesTheLine_FoundByItsItemId()
    {
        // Arrange
        _carts.Setup(carts => carts.UpdateQuantityAsync("line-1", 0, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => CartResult.Success(new Cart { ItemId = "cart-1" }, null));

        // Act
        var json = JsonNode.Parse(await InvokeAsync(new UpdateStoreCartLineTool(), new() { ["id"] = "item-1", ["quantity"] = 0 }));

        // Assert
        Assert.Equal(0, json["item_count"].GetValue<int>());
        Assert.Equal("The line was removed from the cart.", json["message"].GetValue<string>());
        _carts.Verify(carts => carts.UpdateQuantityAsync("line-1", 0, It.IsAny<CancellationToken>()), Times.Once());
    }

    [Fact]
    public async Task UpdateStoreCartLine_DoesNotFindALineOfAnotherCart()
    {
        // Act
        var result = await InvokeAsync(new UpdateStoreCartLineTool(), new() { ["lineId"] = "someone-elses-line", ["quantity"] = 1 });

        // Assert
        Assert.Contains("has no line 'someone-elses-line'", result, StringComparison.Ordinal);
        _carts.Verify(carts => carts.UpdateQuantityAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never());
    }

    [Fact]
    public async Task UpdateStoreCartLine_AnswersWithTheCartsRefusal()
    {
        // Arrange
        _carts.Setup(carts => carts.UpdateQuantityAsync("line-1", 50, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CartResult.Failure(new LocalizedString("stock", "Only 4 of Shirt left."), _cart));

        // Act
        var result = await InvokeAsync(new UpdateStoreCartLineTool(), new() { ["lineId"] = "line-1", ["quantity"] = 50 });

        // Assert
        Assert.Equal("Only 4 of Shirt left.", result);
    }

    [Fact]
    public async Task UpdateStoreCartLine_RefusesANegativeQuantity()
    {
        // Act
        var result = await InvokeAsync(new UpdateStoreCartLineTool(), new() { ["lineId"] = "line-1", ["quantity"] = -1 });

        // Assert
        Assert.Contains("0 or more", result, StringComparison.Ordinal);
        _carts.Verify(carts => carts.GetCurrentAsync(It.IsAny<CancellationToken>()), Times.Never());
    }

    [Fact]
    public async Task AddToStoreCart_PassesThePriceOptionAddOnsAndDetails_ToTheCart()
    {
        // Arrange
        IReadOnlyDictionary<string, string> addOns = null;
        IReadOnlyDictionary<string, string> details = null;

        _carts.Setup(carts => carts.AddAsync("product-1", "price-gift", "variant-1", 1, It.IsAny<IReadOnlyDictionary<string, string>>(), It.IsAny<IReadOnlyDictionary<string, string>>(), It.IsAny<CancellationToken>()))
            .Callback((string _, string _, string _, int _, IReadOnlyDictionary<string, string> chosen, IReadOnlyDictionary<string, string> given, CancellationToken _) =>
            {
                addOns = chosen;
                details = given;
            })
            .ReturnsAsync(CartResult.Success(_cart, new LocalizedString("added", "Shirt was added to your cart.")));

        // Act
        var result = await InvokeAsync(new AddToStoreCartTool(), new()
        {
            ["id"] = "item-1",
            ["priceId"] = "price-gift",
            ["addOns"] = new Dictionary<string, object> { ["engraving"] = "For Sam", ["gift-wrap"] = true, ["card"] = false },
            ["details"] = new Dictionary<string, object> { ["donation.amount"] = "25" },
        });

        // Assert
        Assert.Contains("Shirt was added to your cart.", result, StringComparison.Ordinal);
        Assert.Equal("For Sam", addOns["engraving"]);
        Assert.Equal("true", addOns["gift-wrap"]);
        Assert.False(addOns.ContainsKey("card"));
        Assert.Equal("25", details["donation.amount"]);
    }

    [Fact]
    public async Task AddToStoreCart_AnswersWithTheCartsRefusal_OfAPriceItDoesNotTake()
    {
        // Arrange
        _carts.Setup(carts => carts.AddAsync("product-1", "price-custom", "variant-1", 1, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CartResult.Failure(new LocalizedString("custom", "Shirt asks for an amount, so it can't be added to the cart.")));

        // Act
        var result = await InvokeAsync(new AddToStoreCartTool(), new() { ["id"] = "item-1", ["priceId"] = "price-custom" });

        // Assert
        Assert.Equal("Shirt asks for an amount, so it can't be added to the cart.", result);
    }

    private async Task<string> InvokeAsync(AIFunction tool, Dictionary<string, object> arguments)
    {
        var httpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity()) };

        _carts.Setup(carts => carts.GetCurrentAsync(It.IsAny<CancellationToken>())).ReturnsAsync(_cart);
        _carts.Setup(carts => carts.PriceAsync(It.IsAny<Cart>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Cart cart, CancellationToken _) => new CartPricing
            {
                Cart = cart,
                Currency = "USD",
                Lines = [.. cart.Lines.Select(line => new CartLinePricing { Line = line, Title = "Shirt", UnitPrice = 10m, LineTotal = 10m * line.Quantity })],
            });

        var resolver = new Mock<IAgentItemResolver>();
        resolver.Setup(r => r.ResolveAsync("item-1", It.IsAny<CancellationToken>())).ReturnsAsync(new AgentItem("item-1", "product-1", "variant-1"));
        resolver.Setup(r => r.GetItemId("product-1", "variant-1", It.IsAny<string>())).Returns("item-1");

        using var services = new ServiceCollection()
            .AddSingleton<IHttpContextAccessor>(new HttpContextAccessor { HttpContext = httpContext })
            .AddSingleton(_carts.Object)
            .AddSingleton(resolver.Object)
            .BuildServiceProvider();

        var functionArguments = new AIFunctionArguments { Services = services };

        foreach (var (name, value) in arguments)
        {
            functionArguments[name] = JsonSerializer.SerializeToElement(value);
        }

        return (string)await tool.InvokeAsync(functionArguments, TestContext.Current.CancellationToken);
    }
}
