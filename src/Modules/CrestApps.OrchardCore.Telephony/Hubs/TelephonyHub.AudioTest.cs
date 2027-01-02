using CrestApps.OrchardCore.Telephony.Models;

namespace CrestApps.OrchardCore.Telephony.Hubs;

public sealed partial class TelephonyHub
{
    /// <summary>
    /// Calls the number of the provider's settings that plays back what it hears, for the phone's audio test.
    /// </summary>
    /// <param name="request">The dial request, which names the phone to connect. Its number isn't used.</param>
    /// <returns>A <see cref="TelephonyResult"/> describing the outcome.</returns>
    public Task<TelephonyResult> DialAudioTest(DialRequest request)
    {
        request ??= new DialRequest();
        StampUser(request);

        return ExecuteAsync("Dial", () => DescribeDialRequest(request), (service, token) => service.DialAudioTestAsync(request, token));
    }

    private void StampUser(DialRequest request)
    {
        if (string.IsNullOrEmpty(Context.UserIdentifier))
        {
            return;
        }

        // The caller's identity, so a provider that delivers audio to a per-user browser endpoint (Telnyx WebRTC) can
        // resolve this agent's live soft-phone registration and bridge the outbound call to their browser. Providers
        // without browser audio ignore the key.
        request.Metadata ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        request.Metadata[TelephonyConstants.RequestMetadata.SoftPhoneUserId] = Context.UserIdentifier;
    }
}
