using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Integrations.Rmm.Core.Services;

/// <summary>
/// An account's RMM devices (those the tools still list) as an agreement addition's quantity.
/// </summary>
public sealed class RmmDeviceQuantitySource : IAdditionQuantitySource
{
    private static readonly LocalizationSource _displayName = LocalizationSource.Create<RmmDeviceQuantitySource>("RMM devices of the account");

    private readonly RmmDeviceStore _devices;

    /// <summary>
    /// Initializes a new instance of the <see cref="RmmDeviceQuantitySource"/> class.
    /// </summary>
    public RmmDeviceQuantitySource(RmmDeviceStore devices)
    {
        _devices = devices;
    }

    /// <inheritdoc/>
    public string Kind => RmmConstants.QuantitySourceKind;

    /// <inheritdoc/>
    [JsonIgnore]
    public LocalizationSource DisplayName => _displayName;

    /// <inheritdoc/>
    public async Task<decimal?> GetQuantityAsync(Agreement agreement, DateOnly date, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(agreement);

        return string.IsNullOrEmpty(agreement.AccountId) ? null : await _devices.CountActiveAsync(agreement.AccountId, cancellationToken);
    }
}
