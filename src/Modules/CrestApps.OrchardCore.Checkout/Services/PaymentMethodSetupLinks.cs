using System.Security.Cryptography;
using CrestApps.OrchardCore.Parties.Models;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Caching.Distributed;
using OrchardCore;

namespace CrestApps.OrchardCore.Checkout.Services;

/// <summary>
/// The state a person carries to a payment provider's page and back while they add a payment method: which party it is for,
/// with which provider, and who began it. It lasts an hour, only its own person can use it for its own party, and it adds
/// one payment method: a link that was finished is remembered for as long as it could be opened, so opening it again never
/// brings back a payment method that was removed since.
/// </summary>
public sealed class PaymentMethodSetupLinks
{
    private const string Purpose = "CrestApps.Checkout.PaymentMethodSetup";
    private const string FinishedKeyPrefix = "CrestApps.Checkout.PaymentMethodSetup.Finished:";

    private static readonly TimeSpan _lifetime = TimeSpan.FromHours(1);

    private readonly IDataProtectionProvider _dataProtectionProvider;
    private readonly IDistributedCache _cache;

    /// <summary>
    /// Initializes a new instance of the <see cref="PaymentMethodSetupLinks"/> class.
    /// </summary>
    /// <param name="dataProtectionProvider">Protects the state.</param>
    /// <param name="cache">Remembers the finished links, on every server of the site when a distributed cache is enabled.</param>
    public PaymentMethodSetupLinks(IDataProtectionProvider dataProtectionProvider, IDistributedCache cache)
    {
        _dataProtectionProvider = dataProtectionProvider;
        _cache = cache;
    }

    /// <summary>
    /// Makes the state of a new setup.
    /// </summary>
    /// <param name="party">The party the payment method is added for.</param>
    /// <param name="providerKey">The payment provider.</param>
    /// <param name="userId">The user adding it.</param>
    /// <returns>The protected state.</returns>
    public string Create(PartyRef party, string providerKey, string userId)
        => CreateProtector().Protect(string.Join('\n', IdGenerator.GenerateId(), party.Kind, party.Id, providerKey, userId), _lifetime);

    /// <summary>
    /// Reads a state brought back from the provider's page.
    /// </summary>
    /// <param name="state">The protected state.</param>
    /// <param name="party">The party whose page it came back to.</param>
    /// <param name="userId">The user who brought it.</param>
    /// <returns>The setup, or <see langword="null"/> when it expired, was changed, or belongs to another party or user.</returns>
    public PaymentMethodSetupLink Read(string state, PartyRef party, string userId)
    {
        string[] values;

        try
        {
            values = CreateProtector().Unprotect(state ?? string.Empty).Split('\n');
        }
        catch (Exception exception) when (exception is CryptographicException or FormatException)
        {
            return null;
        }

        return values.Length == 5 &&
            string.Equals(values[1], party.Kind, StringComparison.Ordinal) &&
            string.Equals(values[2], party.Id, StringComparison.Ordinal) &&
            string.Equals(values[4], userId, StringComparison.Ordinal)
                ? new PaymentMethodSetupLink(values[0], values[3])
                : null;
    }

    /// <summary>
    /// Gets whether the setup already added its payment method.
    /// </summary>
    /// <param name="setup">The setup.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns><see langword="true"/> when it did.</returns>
    public async Task<bool> IsFinishedAsync(PaymentMethodSetupLink setup, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(setup);

        return await _cache.GetAsync(FinishedKeyPrefix + setup.Id, cancellationToken) is not null;
    }

    /// <summary>
    /// Records that the setup added its payment method. One left unfinished isn't recorded, so it can still be finished.
    /// </summary>
    /// <param name="setup">The setup.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    public Task FinishAsync(PaymentMethodSetupLink setup, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(setup);

        return _cache.SetAsync(FinishedKeyPrefix + setup.Id, [1], new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = _lifetime }, cancellationToken);
    }

    private ITimeLimitedDataProtector CreateProtector()
        => _dataProtectionProvider.CreateProtector(Purpose).ToTimeLimitedDataProtector();
}

/// <summary>
/// A payment method being added at a payment provider's page.
/// </summary>
/// <param name="Id">The identifier of the setup.</param>
/// <param name="ProviderKey">The key of the payment provider.</param>
public sealed record PaymentMethodSetupLink(string Id, string ProviderKey);
