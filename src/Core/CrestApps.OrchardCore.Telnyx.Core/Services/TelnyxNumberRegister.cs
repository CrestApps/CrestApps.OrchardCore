using System.Text.Json;
using CrestApps.OrchardCore.OutboundRules.Facts;
using CrestApps.OrchardCore.PhoneNumbers;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Options;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Telnyx.Services;

/// <summary>
/// Tells the outbound rules which numbers the Telnyx account has, and how each is registered for texts. An answer is
/// kept for an hour, and is used for longer only while Telnyx can't be asked.
/// </summary>
public sealed class TelnyxNumberRegister : IOutboundCallerIdSource, ISenderRegistrationProvider
{
    private static readonly TimeSpan _fresh = TimeSpan.FromHours(1);

    // A number the account doesn't have may be bought any moment.
    private static readonly TimeSpan _freshWhenNotOwned = TimeSpan.FromMinutes(1);

    private static readonly DistributedCacheEntryOptions _keep = new()
    {
        AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(48),
    };

    private static readonly string[] _tollFreePrefixes = ["+1800", "+1833", "+1844", "+1855", "+1866", "+1877", "+1888"];

    private readonly TelnyxApiClient _client;
    private readonly IDistributedCache _cache;
    private readonly IOptionsMonitor<TelnyxOptions> _options;
    private readonly IPhoneNumberService _phoneNumbers;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="TelnyxNumberRegister"/> class.
    /// </summary>
    /// <param name="client">The Telnyx API client.</param>
    /// <param name="cache">The cache that keeps the answers.</param>
    /// <param name="options">The Telnyx options.</param>
    /// <param name="phoneNumbers">The phone number service, which tells a number's country.</param>
    /// <param name="clock">The clock.</param>
    public TelnyxNumberRegister(
        TelnyxApiClient client,
        IDistributedCache cache,
        IOptionsMonitor<TelnyxOptions> options,
        IPhoneNumberService phoneNumbers,
        IClock clock)
    {
        _client = client;
        _cache = cache;
        _options = options;
        _phoneNumbers = phoneNumbers;
        _clock = clock;
    }

    /// <inheritdoc/>
    public async Task<CallerIdAnswer> FindAsync(PhoneNumber number, CancellationToken cancellationToken = default)
    {
        if (!IsSetUp(number))
        {
            return null;
        }

        return await IsOwnedAsync(number, cancellationToken)
            ? new CallerIdAnswer(CallerIdOwnership.Owned, CanBeCalledBack: true)
            : new CallerIdAnswer(CallerIdOwnership.NotOwned, CanBeCalledBack: false);
    }

    /// <inheritdoc/>
    async Task<SenderRegistrationFact> ISenderRegistrationProvider.FindAsync(PhoneNumber number, CancellationToken cancellationToken)
    {
        // A number of another carrier is that carrier's to say.
        if (!IsSetUp(number) || !await IsOwnedAsync(number, cancellationToken))
        {
            return null;
        }

        var isTollFree = _tollFreePrefixes.Any(prefix => number.Value.StartsWith(prefix, StringComparison.Ordinal));

        // Only the carriers of the United States ask for a registration, of numbers of the United States and of toll-free
        // numbers.
        if (!isTollFree && !string.Equals(_phoneNumbers.GetRegionCode(number.Value), "US", StringComparison.OrdinalIgnoreCase))
        {
            return new SenderRegistrationFact { State = SenderRegistrationState.NotNeeded, AsOfUtc = _clock.UtcNow };
        }

        var (answer, isLastKnown) = await AskAsync<Registration>(
            "registration:" + number.Value,
            _ => _fresh,
            async token =>
            {
                if (isTollFree)
                {
                    var (result, state) = await _client.GetTollFreeRegistrationAsync(number.Value, token);

                    return result.Succeeded ? new Registration(state, null) : null;
                }

                var (campaignResult, campaignState, campaignId) = await _client.GetCampaignRegistrationAsync(number.Value, token);

                return campaignResult.Succeeded ? new Registration(campaignState, campaignId) : null;
            },
            cancellationToken);

        return new SenderRegistrationFact
        {
            State = answer.Value.State,
            CampaignId = answer.Value.CampaignId,
            AsOfUtc = answer.AsOfUtc,
            IsLastKnown = isLastKnown,
        };
    }

    private bool IsSetUp(PhoneNumber number)
        => number.HasValue && !string.IsNullOrWhiteSpace(_options.CurrentValue.ApiKey);

    private async Task<bool> IsOwnedAsync(PhoneNumber number, CancellationToken cancellationToken)
    {
        var (answer, _) = await AskAsync<Ownership>(
            "owned:" + number.Value,
            known => known.IsOwned ? _fresh : _freshWhenNotOwned,
            async token =>
            {
                var (result, isOwned) = await _client.HasNumberAsync(number.Value, token);

                return result.Succeeded ? new Ownership(isOwned) : null;
            },
            cancellationToken);

        return answer.Value.IsOwned;
    }

    private async Task<(Answer<T> Answer, bool IsLastKnown)> AskAsync<T>(
        string key,
        Func<T, TimeSpan> freshFor,
        Func<CancellationToken, Task<T>> askAsync,
        CancellationToken cancellationToken)
        where T : class
    {
        key = "Telnyx:Number:" + key;

        var kept = await _cache.GetAsync(key, cancellationToken) is { } bytes
            ? JsonSerializer.Deserialize<Answer<T>>(bytes)
            : null;

        if (kept is not null && _clock.UtcNow - kept.AsOfUtc < freshFor(kept.Value))
        {
            return (kept, false);
        }

        if (await askAsync(cancellationToken) is { } value)
        {
            var answer = new Answer<T>(value, _clock.UtcNow);

            await _cache.SetAsync(key, JsonSerializer.SerializeToUtf8Bytes(answer), _keep, cancellationToken);

            return (answer, false);
        }

        // Without an older answer nothing is known, which the outbound rules hear as an answer that isn't available.
        return kept is not null
            ? (kept, true)
            : throw new InvalidOperationException("Telnyx couldn't be asked about one of the site's numbers.");
    }

    private sealed record Answer<T>(T Value, DateTime AsOfUtc);

    private sealed record Ownership(bool IsOwned);

    private sealed record Registration(SenderRegistrationState State, string CampaignId);
}
