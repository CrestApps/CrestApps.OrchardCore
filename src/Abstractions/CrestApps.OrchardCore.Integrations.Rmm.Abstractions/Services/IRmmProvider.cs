using System.Text.Json.Serialization;
using CrestApps.OrchardCore.DataConnectors;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Integrations.Rmm.Services;

/// <summary>
/// An RMM vendor: lists organizations and devices through its API and reads its webhooks. A vendor feature registers
/// one with <see cref="RmmProviderServiceCollectionExtensions.AddRmmProvider{TProvider}"/>.
/// </summary>
public interface IRmmProvider
{
    /// <summary>Gets the provider's technical name, kept on connections.</summary>
    string Name { get; }

    /// <summary>Gets the provider's name people see.</summary>
    [JsonIgnore]
    LocalizationSource DisplayName { get; }

    /// <summary>Gets the header the webhook's signature or key comes in.</summary>
    string SignatureHeader { get; }

    /// <summary>Gets the scheme of the webhook signature validator that checks it.</summary>
    string SignatureScheme { get; }

    /// <summary>
    /// Lists the tool's organizations.
    /// </summary>
    /// <param name="connection">The connection, with its address and credentials.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The organizations.</returns>
    Task<IReadOnlyList<RmmOrganizationInfo>> ListOrganizationsAsync(DataConnectorContext connection, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the tool's devices.
    /// </summary>
    /// <param name="connection">The connection, with its address and credentials.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The devices.</returns>
    Task<IReadOnlyList<RmmDeviceInfo>> ListDevicesAsync(DataConnectorContext connection, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads a webhook's body.
    /// </summary>
    /// <param name="payload">The body.</param>
    /// <returns>The alert it raises or clears, or <see langword="null"/> when it is not an alert.</returns>
    RmmAlertEvent ReadWebhook(string payload);

    /// <summary>
    /// The id of a webhook delivery, so a delivery the tool sends twice is stored once.
    /// </summary>
    /// <param name="payload">The body.</param>
    /// <returns>The id, or <see langword="null"/> to use a hash of the body.</returns>
    string DeliveryId(string payload);
}
