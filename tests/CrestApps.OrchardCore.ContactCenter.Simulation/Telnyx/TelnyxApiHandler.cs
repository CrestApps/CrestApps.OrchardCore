namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// Takes the place of the network under the real Telnyx client.
/// </summary>
/// <param name="face">What has the API of the run.</param>
internal sealed class TelnyxApiHandler(TelnyxFace face) : HttpMessageHandler
{
    /// <inheritdoc/>
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        => face.Api.AnswerAsync(request, cancellationToken);
}
