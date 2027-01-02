using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Telnyx;
using CrestApps.OrchardCore.Telnyx.Models;
using CrestApps.OrchardCore.Telnyx.Services;
using CrestApps.OrchardCore.Tests.OutboundRules;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace CrestApps.OrchardCore.Tests.Telnyx;

/// <summary>
/// The Telnyx numbers page's Buy button buys a number through <see cref="TelnyxNumberPurchase"/>. These tests pin what
/// the page did before the code moved there: the number is ordered once and never retried, a refused order adds
/// nothing, and an accepted one adds the number as a Telnyx phone address when addresses are on and the address is
/// valid.
/// </summary>
public sealed class TelnyxNumberPurchaseTests
{
    private const string Number = "+17025550199";

    private readonly RecordingHttpMessageHandler _telnyx = new();
    private readonly Mock<ICatalogManager<OmnichannelChannelEndpoint>> _addresses = new();
    private readonly List<OmnichannelChannelEndpoint> _created = [];

    public TelnyxNumberPurchaseTests()
    {
        _addresses.Setup(manager => manager.NewAsync(It.IsAny<JsonNode>(), It.IsAny<CancellationToken>()))
            .Returns((JsonNode _, CancellationToken _) => ValueTask.FromResult(new OmnichannelChannelEndpoint { ItemId = "address-1" }));
        _addresses.Setup(manager => manager.ValidateAsync(It.IsAny<OmnichannelChannelEndpoint>(), It.IsAny<CancellationToken>()))
            .Returns(() => ValueTask.FromResult(new ValidationResultDetails()));
        _addresses.Setup(manager => manager.CreateAsync(It.IsAny<OmnichannelChannelEndpoint>(), It.IsAny<CancellationToken>()))
            .Returns((OmnichannelChannelEndpoint endpoint, CancellationToken _) =>
            {
                _created.Add(endpoint);

                return ValueTask.CompletedTask;
            });
    }

    /// <summary>
    /// An accepted order adds the number as a Telnyx phone address, and gives the order's id and status.
    /// </summary>
    [Fact]
    public async Task BuyAsync_WhenTheOrderIsAccepted_AddsTheNumberAsAPhoneAddress()
    {
        // Arrange
        _telnyx.RespondWith(HttpStatusCode.OK, """{"data":{"id":"order-1","status":"pending"}}""");

        // Act
        var purchase = await TelnyxNumberPurchase.BuyAsync(Client(), _addresses.Object, Number, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(purchase.Result.Succeeded);
        Assert.Equal(("order-1", "pending"), (purchase.OrderId, purchase.Status));
        var address = Assert.Single(_created);
        Assert.Same(address, purchase.Address);
        Assert.Equal((Number, Number, OmnichannelConstants.Channels.Phone, TelnyxConstants.ProviderTechnicalName), (address.DisplayText, address.Value, address.Channel, address.ProviderName));
        Assert.Equal([OmnichannelConstants.Channels.Phone], address.Capabilities);

        var request = Assert.Single(_telnyx.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.EndsWith("number_orders", request.Path, StringComparison.Ordinal);
        Assert.Contains(Number[1..], request.Body, StringComparison.Ordinal);
    }

    /// <summary>
    /// A refused order adds no address and is not tried again.
    /// </summary>
    [Theory]
    [InlineData(HttpStatusCode.UnprocessableEntity)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task BuyAsync_WhenTheOrderIsRefused_AddsNothing_AndIsNotRetried(HttpStatusCode statusCode)
    {
        // Arrange
        _telnyx.AlwaysRespondWith(statusCode, """{"errors":[{"detail":"Number not available."}]}""");

        // Act
        var purchase = await TelnyxNumberPurchase.BuyAsync(Client(), _addresses.Object, Number, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(purchase.Result.Succeeded);
        Assert.Null(purchase.Address);
        Assert.Single(_telnyx.Requests);
        Assert.Empty(_addresses.Invocations);
    }

    /// <summary>
    /// An address the catalog refuses is not added; the number is still bought.
    /// </summary>
    [Fact]
    public async Task BuyAsync_WhenTheAddressIsInvalid_BuysTheNumberWithoutAnAddress()
    {
        // Arrange
        _telnyx.RespondWith(HttpStatusCode.OK, """{"data":{"id":"order-1","status":"pending"}}""");
        _addresses.Setup(manager => manager.ValidateAsync(It.IsAny<OmnichannelChannelEndpoint>(), It.IsAny<CancellationToken>()))
            .Returns(() =>
            {
                var result = new ValidationResultDetails();
                result.Fail(new ValidationResult("That address is used already."));

                return ValueTask.FromResult(result);
            });

        // Act
        var purchase = await TelnyxNumberPurchase.BuyAsync(Client(), _addresses.Object, Number, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(purchase.Result.Succeeded);
        Assert.Null(purchase.Address);
        Assert.Empty(_created);
    }

    /// <summary>
    /// With Omnichannel addresses off, the number is bought and no address is added.
    /// </summary>
    [Fact]
    public async Task BuyAsync_WithAddressesOff_BuysTheNumberOnly()
    {
        // Arrange
        _telnyx.RespondWith(HttpStatusCode.OK, """{"data":{"id":"order-1","status":"pending"}}""");

        // Act
        var purchase = await TelnyxNumberPurchase.BuyAsync(Client(), endpoints: null, Number, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(purchase.Result.Succeeded);
        Assert.Null(purchase.Address);
    }

    private TelnyxApiClient Client()
        => new(
            new HttpClient(_telnyx) { BaseAddress = new Uri("https://api.telnyx.com/v2/") },
            new TestOptionsMonitor<TelnyxOptions>(new TelnyxOptions
            {
                ApiBaseUrl = "https://api.telnyx.com/v2/",
                ApiKey = "test-api-key",
            }),
            new TelnyxApiRetryPolicy(TimeSpan.Zero),
            TestOutbound.Allowing.Legs,
            NullLogger<TelnyxApiClient>.Instance);
}
