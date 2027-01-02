using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using CrestApps.OrchardCore.Asterisk.Models;
using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.OutboundRules;
using CrestApps.OrchardCore.Telephony;

namespace CrestApps.OrchardCore.Asterisk.Services;

internal sealed partial class AsteriskAriClient
{
    /// <inheritdoc/>
    public async Task<AsteriskAriChannel> OriginateAsync(
        AsteriskAriOriginateRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var settings = await ResolveSettingsAsync(nameof(OriginateAsync));
        ValidateOriginateRequest(request);

        var app = string.IsNullOrWhiteSpace(request.App)
            ? settings.ApplicationName
            : request.App;
        var query = new Dictionary<string, string>
        {
            ["endpoint"] = request.Leg.IsInternal
                ? request.Leg.Endpoint
                : AsteriskSettingsUtilities.ResolveEndpoint(settings.EndpointTemplate, request.Leg.Endpoint),
            ["app"] = app,
            ["channelId"] = request.ChannelId,
            ["appArgs"] = string.Join(',', request.AppArgs ?? Array.Empty<string>()),
        };

        if (!string.IsNullOrWhiteSpace(request.CallerId))
        {
            query["callerId"] = request.CallerId;
        }

        var timeoutSeconds = request.TimeoutSeconds > 0
            ? request.TimeoutSeconds
            : settings.TimeoutSeconds;

        if (timeoutSeconds > 0)
        {
            query["timeout"] = timeoutSeconds.ToString(CultureInfo.InvariantCulture);
        }

        var variables = request.Variables is null
            ? new Dictionary<string, string>(StringComparer.Ordinal)
            : new Dictionary<string, string>(request.Variables, StringComparer.Ordinal);
        variables[AsteriskConstants.OriginationMarkerVariableName] = AsteriskAriConstants.OriginationMarkerValue;

        using var content = JsonContent.Create(new AsteriskAriVariablesPayload
        {
            Variables = variables,
        }, options: JsonOptions);

        if (await _outboundLegs.TryUseAsync(request.Leg, ConsentChannels.Phone, request.CallerId, cancellationToken) is OutboundPermitProblem problem)
        {
            throw new InvalidOperationException($"The call wasn't placed: its outbound permit can't be used ({problem}).");
        }

        using var response = await SendAsync(settings, HttpMethod.Post, "channels", query, content, nameof(OriginateAsync), cancellationToken);

        // A channel id that exists already is a call that was placed.
        await _outboundLegs.ReportAsync(
            request.Leg,
            response.IsSuccessStatusCode || response.StatusCode == HttpStatusCode.Conflict
                ? OutboundAttemptState.Accepted
                : TelephonyProviderResponse.IsAmbiguousStatusCode(response.StatusCode) ? OutboundAttemptState.Unknown : OutboundAttemptState.NotAccepted,
            request.ChannelId,
            cancellationToken);

        if (response.StatusCode == HttpStatusCode.Conflict)
        {
            return await GetChannelAsync(settings, request.ChannelId, nameof(OriginateAsync), cancellationToken);
        }

        await EnsureSuccessAsync(response, nameof(OriginateAsync), cancellationToken);

        return await ReadJsonAsync<AsteriskAriChannel>(response, nameof(OriginateAsync), cancellationToken) ??
            await GetChannelAsync(settings, request.ChannelId, nameof(OriginateAsync), cancellationToken);
    }
}
