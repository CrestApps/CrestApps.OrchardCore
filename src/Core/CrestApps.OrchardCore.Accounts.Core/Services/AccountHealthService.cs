using System.Security.Claims;
using CrestApps.OrchardCore.Accounts.Models;
using Microsoft.Extensions.Logging;
using OrchardCore.Entities;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Accounts.Services;

/// <summary>
/// Combines the signals of every <see cref="IAccountHealthSignalProvider"/> into an account's health, weighted by
/// <see cref="AccountHealthSettings"/>. A provider that fails is left out of the score, never the whole card.
/// </summary>
public sealed class AccountHealthService : IAccountHealthService
{
    private readonly IEnumerable<IAccountHealthSignalProvider> _providers;
    private readonly ISiteService _siteService;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="AccountHealthService"/> class.
    /// </summary>
    public AccountHealthService(
        IEnumerable<IAccountHealthSignalProvider> providers,
        ISiteService siteService,
        ILogger<AccountHealthService> logger)
    {
        _providers = providers;
        _siteService = siteService;
        _logger = logger;
    }

    /// <inheritdoc/>
    public IReadOnlyList<AccountHealthSignalDescriptor> Describe()
        => [.. _providers.SelectMany(provider => provider.Describe())
            .DistinctBy(descriptor => descriptor.Key, StringComparer.OrdinalIgnoreCase)];

    /// <inheritdoc/>
    public async Task<AccountHealth> GetHealthAsync(string accountId, ClaimsPrincipal viewer, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(accountId) || viewer is null)
        {
            return new AccountHealth();
        }

        var signals = new List<AccountHealthSignal>();

        foreach (var provider in _providers)
        {
            try
            {
                signals.AddRange(await provider.GetSignalsAsync(accountId, viewer, cancellationToken) ?? []);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                _logger.LogWarning(exception, "The account health provider {Provider} failed; its signals are left out.", provider.GetType().Name);
            }
        }

        var settings = (await _siteService.GetSiteSettingsAsync()).GetOrCreate<AccountHealthSettings>();
        var weights = new Dictionary<string, int>(settings.Weights ?? [], StringComparer.OrdinalIgnoreCase);

        return new AccountHealth
        {
            Score = AccountHealthScore.Combine(signals, weights),
            Signals = signals,
        };
    }
}
