using System.Net;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using CrestApps.OrchardCore.AgenticCommerce;
using CrestApps.OrchardCore.AgenticCommerce.Core.Models;
using CrestApps.OrchardCore.AgenticCommerce.Core.Services;
using CrestApps.OrchardCore.AgenticCommerce.Models;
using CrestApps.OrchardCore.AgenticCommerce.Services;
using CrestApps.OrchardCore.AgenticCommerce.Ucp;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Testing;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore;
using OrchardCore.Entities;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Commerce.IntegrationTests;

/// <summary>
/// The buyer of an embedded checkout (UCP), which an agent platform shows in a frame of its own page. When the store
/// checkout ended, the frame's next call starts another one, and it is still the buyer's.
/// </summary>
[Collection(CommerceApiCollection.Name)]
public sealed partial class EmbeddedCheckoutBuyerTests
{
    private static readonly string _version = UcpConstants.Versions[0];

    private readonly CommerceApiFixture _fixture;

    public EmbeddedCheckoutBuyerTests(CommerceApiFixture fixture)
    {
        _fixture = fixture;
    }

    /// <summary>
    /// The new store checkout and its order are the buyer's, whichever browser makes the frame's call.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ABuyerWhoIsSignedIn_KeepsTheCheckoutTheFrameStartsAgain(bool inTheirBrowser)
    {
        // Arrange
        var link = await CreateCheckoutAsync();
        var (userId, buyer) = await _fixture.CreateCustomerAsync(TestContext.Current.CancellationToken);
        var (_, other) = await _fixture.CreateCustomerAsync(TestContext.Current.CancellationToken);

        using (buyer)
        using (other)
        {
            var page = await buyer.GetStringAsync(link, TestContext.Current.CancellationToken);
            var state = JsonNode.Parse(ConfigPattern().Match(page).Groups[1].Value)["stateUrl"].GetValue<string>();
            var first = await ReadSessionAsync(link);

            await _fixture.InTenantAsync(services => services.GetRequiredService<ICheckoutEngine>().CancelAsync(first.SessionId, "It ran out.", TestContext.Current.CancellationToken));

            // Act
            using var answer = await (inTheirBrowser ? buyer : other).GetAsync(state, TestContext.Current.CancellationToken);

            // Assert
            Assert.Equal(HttpStatusCode.OK, answer.StatusCode);

            var second = await ReadSessionAsync(link);

            Assert.NotEqual(first.SessionId, second.SessionId);
            Assert.Equal((userId, userId), (first.OwnerId, first.OrderUserId));
            Assert.Equal((userId, userId), (second.OwnerId, second.OrderUserId));
        }
    }

    [GeneratedRegex("id=\"agent-embedded-checkout-config\">(.*?)</script>", RegexOptions.Singleline)]
    private static partial Regex ConfigPattern();

    private Task<(string SessionId, string OwnerId, string OrderUserId)> ReadSessionAsync(string link)
        => _fixture.InTenantAsync(async services =>
        {
            var token = link[(link.LastIndexOf('/') + 1)..link.IndexOf('?', StringComparison.Ordinal)];
            var checkout = await services.GetRequiredService<IAgentCheckoutStore>().FindByIdAsync(
                services.GetRequiredService<AgentSiteUrls>().ReadHandoffToken(Uri.UnescapeDataString(token)),
                TestContext.Current.CancellationToken);
            var session = await services.GetRequiredService<ICheckoutSessionStore>().GetAsync(checkout.CheckoutSessionId, TestContext.Current.CancellationToken);

            var order = await services.GetRequiredService<IOrderStore>().FindByIdAsync(checkout.OrderId, TestContext.Current.CancellationToken);

            return (session.SessionId, session.OwnerId, order.UserId);
        });

    // A checkout a platform started for a buyer the store doesn't know, as the link the platform frames.
    private async Task<string> CreateCheckoutAsync()
    {
        using var client = _fixture.CreateClient();
        var productId = await GuestCheckoutApiTests.FindPurchasableAsync(client);
        var product = await client.GetAsync("products/" + productId);
        var itemId = product.Json["sku"]?.GetValue<string>() is { Length: > 0 } sku ? sku : productId;

        await _fixture.InTenantAsync(async services =>
        {
            var sites = services.GetRequiredService<ISiteService>();
            var site = await sites.LoadSiteSettingsAsync();

            var settings = site.GetOrCreate<AgenticCommerceSettings>();

            settings.AllowEmbeddedCheckout = true;
            site.Put(settings);

            await sites.UpdateSiteSettingsAsync(site);
        });

        return await _fixture.InTenantAsync(async services =>
        {
            var platform = new AgentPlatform
            {
                ItemId = IdGenerator.GenerateId(),
                Name = "Test agent " + Guid.NewGuid().ToString("N")[..6],
                Enabled = true,
                TestMode = true,
                Protocols = [AgenticCommerceConstants.Protocols.Ucp],
                EmbeddedCheckoutOrigins = ["https://agent.example"],
                CreatedUtc = DateTime.UtcNow,
            };

            await services.GetRequiredService<IAgentPlatformStore>().CreateAsync(platform, TestContext.Current.CancellationToken);

            var httpContext = services.GetRequiredService<IHttpContextAccessor>().HttpContext;

            httpContext.Request.Scheme = _fixture.BaseAddress.Scheme;
            httpContext.Request.Host = new HostString(_fixture.BaseAddress.Authority);
            httpContext.User = AgentPrincipal.Create(platform.ItemId);

            var result = await services.GetRequiredService<IAgentCheckoutService>().CreateAsync(
                new AgentCheckoutContext
                {
                    PlatformId = platform.ItemId,
                    Protocol = AgenticCommerceConstants.Protocols.Ucp,
                    ProtocolVersion = _version,
                    TestMode = true,
                    OwnsUnitOfWork = true,
                },
                new AgentCheckoutInput { Lines = [new AgentCheckoutLineInput { ItemId = itemId, Quantity = 1 }] },
                TestContext.Current.CancellationToken);

            Assert.True(result.Succeeded, result.Error);

            return new Uri(result.View.ContinueUrl).AbsolutePath + "?ec_version=" + _version;
        });
    }
}
