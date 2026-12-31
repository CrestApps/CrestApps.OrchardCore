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
using OrchardCore.Locking.Distributed;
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
    /// The new store checkout is the buyer's, whichever browser makes the frame's call.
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
            Assert.Equal((userId, userId), (first.OwnerId, second.OwnerId));

            // Nobody pressed Continue in the frame, so neither order is in an account.
            Assert.Equal((null, null), (first.OrderUserId, second.OrderUserId));
        }
    }

    /// <summary>
    /// The agent changes the items after the buyer pressed Continue, which starts another store checkout. It is theirs too,
    /// with its order.
    /// </summary>
    [Fact]
    public async Task ABuyerWhoPressedContinue_KeepsTheCheckoutTheAgentStartsAgain()
    {
        // Arrange
        var link = await CreateCheckoutAsync();
        var address = link[..link.IndexOf('?', StringComparison.Ordinal)];
        var (userId, buyer) = await _fixture.CreateCustomerAsync(TestContext.Current.CancellationToken);

        using (buyer)
        {
            using var content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = OrchardTestHost.AntiforgeryToken(await buyer.GetStringAsync(address, TestContext.Current.CancellationToken)),
            });
            using var continued = await buyer.PostAsync(address, content, TestContext.Current.CancellationToken);

            Assert.Equal(HttpStatusCode.Redirect, continued.StatusCode);
        }

        var first = await ReadSessionAsync(link);

        // Act
        await _fixture.InTenantAsync(async services =>
        {
            var checkout = await services.GetRequiredService<IAgentCheckoutStore>().FindByIdAsync(ReadCheckoutId(services, link), TestContext.Current.CancellationToken);

            services.GetRequiredService<IHttpContextAccessor>().HttpContext.User = AgentPrincipal.Create(checkout.PlatformId);

            var result = await services.GetRequiredService<IAgentCheckoutService>().UpdateAsync(
                new AgentCheckoutContext { PlatformId = checkout.PlatformId, Protocol = checkout.Protocol, ProtocolVersion = checkout.ProtocolVersion, TestMode = true, OwnsUnitOfWork = true },
                checkout.ItemId,
                new AgentCheckoutUpdate { Lines = [new AgentCheckoutLineInput { ItemId = checkout.Lines[0].ItemId, Quantity = 2 }] },
                TestContext.Current.CancellationToken);

            Assert.True(result.Succeeded, result.Error);
        });

        // Assert
        var second = await ReadSessionAsync(link);

        Assert.NotEqual(first.SessionId, second.SessionId);
        Assert.Equal((userId, userId), (first.OwnerId, first.OrderUserId));
        Assert.Equal((userId, userId), (second.OwnerId, second.OrderUserId));
    }

    /// <summary>
    /// A platform's page can load its frame twice in a row. Both show the buyer the checkout, and it opens in their browser.
    /// </summary>
    [Fact]
    public async Task ABuyerWhoIsSignedIn_CanOpenTheFrameTwiceAtOnce()
    {
        var (_, buyer) = await _fixture.CreateCustomerAsync(TestContext.Current.CancellationToken);

        using (buyer)
        {
            for (var round = 0; round < 6; round++)
            {
                var link = await CreateCheckoutAsync();
                var pages = await Task.WhenAll(
                    buyer.GetStringAsync(link, TestContext.Current.CancellationToken),
                    buyer.GetStringAsync(link, TestContext.Current.CancellationToken));

                Assert.All(pages, page => Assert.Matches(ConfigPattern(), page));

                using var step = await buyer.GetAsync(JsonNode.Parse(ConfigPattern().Match(pages[0]).Groups[1].Value)["checkoutUrl"].GetValue<string>(), TestContext.Current.CancellationToken);

                Assert.Equal(HttpStatusCode.OK, step.StatusCode);
            }
        }
    }

    /// <summary>
    /// The same for a guest. The second load may be told that the checkout is open elsewhere when the first one has it
    /// already; it opens in their browser either way.
    /// </summary>
    [Fact]
    public async Task AGuest_CanOpenTheFrameTwiceAtOnce()
    {
        for (var round = 0; round < 6; round++)
        {
            var link = await CreateCheckoutAsync();

            using var guest = await _fixture.CreateBrowserClientAsync(TestContext.Current.CancellationToken);

            var pages = await Task.WhenAll(
                guest.GetStringAsync(link, TestContext.Current.CancellationToken),
                guest.GetStringAsync(link, TestContext.Current.CancellationToken));
            var shown = pages.Select(page => ConfigPattern().Match(page)).First(match => match.Success);

            using var step = await guest.GetAsync(JsonNode.Parse(shown.Groups[1].Value)["checkoutUrl"].GetValue<string>(), TestContext.Current.CancellationToken);

            Assert.Equal(HttpStatusCode.OK, step.StatusCode);
        }
    }

    /// <summary>
    /// The agent checkout notes which store checkout a frame gave to a guest. Without the note, the second of two loads in the
    /// same moment is refused, and a browser that dropped the first one's answer can't open the checkout anymore.
    /// </summary>
    [Fact]
    public async Task AGuestsFirstLoadOfTheFrame_IsNotedOnTheAgentCheckout()
    {
        // Arrange
        var link = await CreateCheckoutAsync();

        using var guest = await _fixture.CreateBrowserClientAsync(TestContext.Current.CancellationToken);

        // Act
        var page = await guest.GetStringAsync(link, TestContext.Current.CancellationToken);

        // Assert
        Assert.Matches(ConfigPattern(), page);

        await _fixture.InTenantAsync(async services =>
        {
            var checkout = await services.GetRequiredService<IAgentCheckoutStore>().FindByIdAsync(ReadCheckoutId(services, link), TestContext.Current.CancellationToken);

            Assert.False(string.IsNullOrEmpty(checkout.CheckoutSessionId));
            Assert.Equal(checkout.CheckoutSessionId, checkout.FramedCheckoutSessionId);
        });
    }

    /// <summary>
    /// A buyer can load the frame again while the agent's call holds the checkout: it is theirs, so it opens at once, and
    /// the load holds nothing afterwards.
    /// </summary>
    [Fact]
    public async Task AFrameOfACheckoutThatWasGiven_OpensWhileTheAgentHoldsIt()
    {
        // Arrange
        var link = await CreateCheckoutAsync();

        using var guest = await _fixture.CreateBrowserClientAsync(TestContext.Current.CancellationToken);
        await guest.GetStringAsync(link, TestContext.Current.CancellationToken);

        await _fixture.InTenantAsync(async services =>
        {
            var locks = services.GetRequiredService<IDistributedLock>();
            var key = AgentCheckoutService.GetLockKey(ReadCheckoutId(services, link));
            var (locker, locked) = await locks.TryAcquireLockAsync(key, TimeSpan.FromSeconds(5), TimeSpan.FromMinutes(1));

            Assert.True(locked);

            await using (locker)
            {
                // Act: a load that waited would take 10 seconds.
                var page = await guest.GetStringAsync(link, TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(8), TestContext.Current.CancellationToken);

                // Assert
                Assert.Matches(ConfigPattern(), page);
            }

            var (free, isFree) = await locks.TryAcquireLockAsync(key, TimeSpan.Zero, TimeSpan.FromMinutes(1));

            Assert.True(isFree);

            await free.DisposeAsync();
        });
    }

    [GeneratedRegex("id=\"agent-embedded-checkout-config\">(.*?)</script>", RegexOptions.Singleline)]
    private static partial Regex ConfigPattern();

    private Task<(string SessionId, string OwnerId, string OrderUserId)> ReadSessionAsync(string link)
        => _fixture.InTenantAsync(async services =>
        {
            var checkout = await services.GetRequiredService<IAgentCheckoutStore>().FindByIdAsync(ReadCheckoutId(services, link), TestContext.Current.CancellationToken);
            var session = await services.GetRequiredService<ICheckoutSessionStore>().GetAsync(checkout.CheckoutSessionId, TestContext.Current.CancellationToken);

            var order = await services.GetRequiredService<IOrderStore>().FindByIdAsync(checkout.OrderId, TestContext.Current.CancellationToken);

            return (session.SessionId, session.OwnerId, order.UserId);
        });

    private static string ReadCheckoutId(IServiceProvider services, string link)
        => services.GetRequiredService<AgentSiteUrls>().ReadHandoffToken(Uri.UnescapeDataString(link[(link.LastIndexOf('/') + 1)..link.IndexOf('?', StringComparison.Ordinal)]));

    // A checkout a platform started for a buyer the store doesn't know, as the link the platform frames.
    private async Task<string> CreateCheckoutAsync()
    {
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
                new AgentCheckoutInput { Lines = [new AgentCheckoutLineInput { ItemId = CommerceApiFixture.AgentsSku, Quantity = 1 }] },
                TestContext.Current.CancellationToken);

            Assert.True(result.Succeeded, result.Error);

            return new Uri(result.View.ContinueUrl).AbsolutePath + "?ec_version=" + _version;
        });
    }
}
