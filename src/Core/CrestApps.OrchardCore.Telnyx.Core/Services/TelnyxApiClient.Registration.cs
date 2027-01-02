using System.Net;
using System.Text.Json;
using CrestApps.OrchardCore.OutboundRules.Facts;

namespace CrestApps.OrchardCore.Telnyx.Services;

/// <summary>
/// How a number that sends texts is registered: a long code's 10DLC campaign and brand, and a toll-free number's
/// verification.
/// </summary>
public sealed partial class TelnyxApiClient
{
    /// <summary>
    /// Returns whether a number belongs to the account.
    /// </summary>
    /// <param name="phoneNumber">The number, in E.164 form.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The answer, or the failure.</returns>
    public async Task<(TelnyxApiResult Result, bool IsOwned)> HasNumberAsync(string phoneNumber, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(phoneNumber);

        var (result, json) = await SendAsync(HttpMethod.Get, $"phone_numbers?filter[phone_number]={Uri.EscapeDataString(phoneNumber)}", body: null, retryable: true, cancellationToken);

        return (result, ReadArray(json).Any(item => string.Equals(ReadString(item, "phone_number"), phoneNumber, StringComparison.Ordinal)));
    }

    /// <summary>
    /// Returns how a long code is registered for texts from an application.
    /// </summary>
    /// <param name="phoneNumber">The number, in E.164 form.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The state and the campaign, or the failure.</returns>
    public async Task<(TelnyxApiResult Result, SenderRegistrationState State, string CampaignId)> GetCampaignRegistrationAsync(string phoneNumber, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(phoneNumber);

        var (result, json) = await SendAsync(HttpMethod.Get, $"10dlc/phone_number_campaigns/{Uri.EscapeDataString(phoneNumber)}", body: null, retryable: true, cancellationToken);

        // A number on no campaign isn't found, which is the answer and not a failure.
        if (result.StatusCode == HttpStatusCode.NotFound)
        {
            return (TelnyxApiResult.Success(HttpStatusCode.NotFound), SenderRegistrationState.NotRegistered, null);
        }

        if (!result.Succeeded || Record(json) is not JsonElement assignment)
        {
            return (result.Succeeded ? TelnyxApiResult.Failure(result.StatusCode, "Telnyx sent no record of the number.") : result, default, null);
        }

        var campaignId = ReadString(assignment, "campaignId") ?? ReadString(assignment, "telnyxCampaignId");
        var state = ReadString(assignment, "assignmentStatus")?.ToUpperInvariant() switch
        {
            "ASSIGNED" => SenderRegistrationState.Registered,
            string status when status.StartsWith("FAILED", StringComparison.Ordinal) => SenderRegistrationState.Rejected,
            _ => SenderRegistrationState.Pending,
        };

        if (state != SenderRegistrationState.Registered || string.IsNullOrEmpty(campaignId))
        {
            return (result, state, campaignId);
        }

        // The carriers stop a number whose campaign or brand they stopped, although the number is still on it.
        var (campaignResult, campaignJson) = await SendAsync(HttpMethod.Get, $"10dlc/campaign/{Uri.EscapeDataString(campaignId)}", body: null, retryable: true, cancellationToken);

        return campaignResult.Succeeded && Record(campaignJson) is JsonElement campaign
            ? (campaignResult, ReadCampaignState(campaign), campaignId)
            : (campaignResult.Succeeded ? TelnyxApiResult.Failure(campaignResult.StatusCode, "Telnyx sent no record of the campaign.") : campaignResult, default, campaignId);
    }

    /// <summary>
    /// Returns whether a toll-free number is verified for texts.
    /// </summary>
    /// <param name="phoneNumber">The number, in E.164 form.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The state, or the failure.</returns>
    public async Task<(TelnyxApiResult Result, SenderRegistrationState State)> GetTollFreeRegistrationAsync(string phoneNumber, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(phoneNumber);

        var (result, json) = await SendAsync(
            HttpMethod.Get,
            $"messaging_tollfree/verification/requests?page=1&page_size=20&phone_number={Uri.EscapeDataString(phoneNumber)}",
            body: null,
            retryable: true,
            cancellationToken);

        if (!result.Succeeded)
        {
            return (result, default);
        }

        var states = ReadRecords(json)
            .Select(item => ReadString(item, "verificationStatus")?.ToUpperInvariant())
            .ToArray();

        // A number refused first and verified on a second request is verified.
        return (result, states switch
        {
            [] => SenderRegistrationState.NotRegistered,
            _ when states.Contains("VERIFIED") => SenderRegistrationState.Registered,
            _ when states.All(state => state == "REJECTED") => SenderRegistrationState.Rejected,
            _ => SenderRegistrationState.Pending,
        });
    }

    private static SenderRegistrationState ReadCampaignState(JsonElement campaign)
    {
        // Telnyx says it in two fields: what it did with the campaign itself, and what the registry says about it.
        var states = new[] { ReadString(campaign, "campaignStatus"), ReadString(campaign, "status") }
            .Where(state => !string.IsNullOrEmpty(state))
            .Select(state => state.ToUpperInvariant())
            .ToArray();

        if (states.Any(state => state.Contains("FAILED", StringComparison.Ordinal) ||
            state.Contains("REJECTED", StringComparison.Ordinal) ||
            state.Contains("EXPIRED", StringComparison.Ordinal) ||
            state.Contains("SUSPENDED", StringComparison.Ordinal) ||
            state.Contains("DEACTIVATED", StringComparison.Ordinal)))
        {
            return SenderRegistrationState.Rejected;
        }

        return states.Any(state => state.Contains("PENDING", StringComparison.Ordinal))
            ? SenderRegistrationState.Pending
            : SenderRegistrationState.Registered;
    }

    // The 10DLC and toll-free calls answer with the record itself, where the others wrap it in "data".
    private static JsonElement? Record(JsonElement? json)
        => json is not JsonElement { ValueKind: JsonValueKind.Object } root
            ? null
            : root.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Object ? data : root;

    private static IEnumerable<JsonElement> ReadRecords(JsonElement? json)
        => json is JsonElement { ValueKind: JsonValueKind.Object } root && root.TryGetProperty("records", out var records) && records.ValueKind == JsonValueKind.Array
            ? records.EnumerateArray()
            : ReadArray(json);
}
