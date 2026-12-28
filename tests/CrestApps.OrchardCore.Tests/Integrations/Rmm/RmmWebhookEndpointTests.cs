using CrestApps.OrchardCore.Integrations.Rmm.Endpoints;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Http;

namespace CrestApps.OrchardCore.Tests.Integrations.Rmm;

/// <summary>
/// The RMM webhook takes a body only up to its limit, even from a caller that declares no length.
/// </summary>
public sealed class RmmWebhookEndpointTests
{
    [Fact]
    public async Task ABodyOverTheLimit_WithoutALength_IsRefusedBeforeItIsRead()
    {
        // Arrange
        var body = new EndlessStream();
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Body = body;

        // Act: nothing past the size check runs, so nothing past it is needed.
        var result = await RmmWebhookEndpoint.HandleAsync("connection", httpContext, receiver: null, shellHost: null, shellSettings: null, logger: null);

        // Assert
        Assert.Equal(StatusCodes.Status413PayloadTooLarge, Assert.IsType<IStatusCodeHttpResult>(result, exactMatch: false).StatusCode);
        Assert.True(body.BytesProduced < RmmWebhookEndpoint.MaxBodyLength * 2);
    }
}
