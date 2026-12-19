using System.Text.Json.Serialization;
using CrestApps.OrchardCore.DataConnectors;
using CrestApps.OrchardCore.Integrations.Rmm.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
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

/// <summary>
/// An organization (client) of an RMM tool.
/// </summary>
/// <param name="ExternalId">Its id in the tool.</param>
/// <param name="Name">Its name.</param>
public sealed record RmmOrganizationInfo(string ExternalId, string Name);

/// <summary>
/// A device of an RMM tool.
/// </summary>
public sealed class RmmDeviceInfo
{
    /// <summary>Gets or sets the device's id in the tool.</summary>
    public string ExternalId { get; set; }

    /// <summary>Gets or sets the organization's id in the tool.</summary>
    public string ExternalOrganizationId { get; set; }

    /// <summary>Gets or sets the name.</summary>
    public string Name { get; set; }

    /// <summary>Gets or sets the kind of device.</summary>
    public string DeviceClass { get; set; }

    /// <summary>Gets or sets the serial number.</summary>
    public string SerialNumber { get; set; }

    /// <summary>Gets or sets the manufacturer.</summary>
    public string Manufacturer { get; set; }

    /// <summary>Gets or sets the model.</summary>
    public string Model { get; set; }

    /// <summary>Gets or sets the operating system.</summary>
    public string OperatingSystem { get; set; }

    /// <summary>Gets or sets when the device last reported.</summary>
    public DateTime? LastContactUtc { get; set; }
}

/// <summary>
/// An alert a webhook raises or clears.
/// </summary>
public sealed class RmmAlertEvent
{
    /// <summary>Gets or sets the key that names the alert in the tool: the same for its raise and its clear.</summary>
    public string AlertKey { get; set; }

    /// <summary>Gets or sets whether the webhook says the alert cleared.</summary>
    public bool Cleared { get; set; }

    /// <summary>Gets or sets the device's id in the tool.</summary>
    public string ExternalDeviceId { get; set; }

    /// <summary>Gets or sets the device's name.</summary>
    public string DeviceName { get; set; }

    /// <summary>Gets or sets the organization's id in the tool.</summary>
    public string ExternalOrganizationId { get; set; }

    /// <summary>Gets or sets the severity.</summary>
    public string Severity { get; set; }

    /// <summary>Gets or sets the title.</summary>
    public string Title { get; set; }

    /// <summary>Gets or sets the message.</summary>
    public string Message { get; set; }

    /// <summary>Gets or sets when it happened.</summary>
    public DateTime? OccurredUtc { get; set; }
}

/// <summary>
/// What became of an alert event.
/// </summary>
public enum RmmAlertOutcome
{
    /// <summary>A new alert opened a ticket.</summary>
    Created,

    /// <summary>The alert was already open: it counts another occurrence.</summary>
    Repeated,

    /// <summary>The alert cleared (and its ticket was solved when the connection says so).</summary>
    Cleared,

    /// <summary>Nothing was done: the connection is off, or a clear came for no open alert.</summary>
    Ignored,

    /// <summary>The ticket could not be opened.</summary>
    Failed,
}

/// <summary>
/// The result of handling an alert event.
/// </summary>
/// <param name="Outcome">What became of it.</param>
/// <param name="Alert">The alert record.</param>
/// <param name="Error">Why it failed, or <see langword="null"/>.</param>
public sealed record RmmAlertResult(RmmAlertOutcome Outcome, RmmAlert Alert, string Error = null);

/// <summary>
/// Turns alert events into tickets, once per alert key, and solves the ticket when the alert clears and the connection
/// says so; alerts of organizations nobody mapped go to the connection's triage desk.
/// </summary>
public interface IRmmAlertService
{
    /// <summary>
    /// Handles an alert event of a connection.
    /// </summary>
    /// <param name="connection">The connection.</param>
    /// <param name="alert">The event.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>What became of it.</returns>
    Task<RmmAlertResult> HandleAsync(RmmConnection connection, RmmAlertEvent alert, CancellationToken cancellationToken = default);
}

/// <summary>
/// The result of a device sync.
/// </summary>
/// <param name="Devices">The devices the tool listed.</param>
/// <param name="Unmapped">How many belong to organizations nobody mapped.</param>
/// <param name="Error">Why the sync failed, or <see langword="null"/>.</param>
public sealed record RmmSyncResult(IReadOnlyList<RmmDevice> Devices, int Unmapped, string Error = null)
{
    /// <summary>Gets whether the sync succeeded.</summary>
    public bool Succeeded => Error is null;
}

/// <summary>
/// Syncs a connection's devices: lists them through the provider, keeps a device record each, maps them to accounts.
/// </summary>
public interface IRmmSyncService
{
    /// <summary>
    /// Syncs a connection's devices.
    /// </summary>
    /// <param name="connection">The connection.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The devices.</returns>
    Task<RmmSyncResult> SyncAsync(RmmConnection connection, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the organizations of a connection's tool.
    /// </summary>
    /// <param name="connection">The connection.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The organizations, or an empty list when the tool can't be reached.</returns>
    Task<IReadOnlyList<RmmOrganizationInfo>> ListOrganizationsAsync(RmmConnection connection, CancellationToken cancellationToken = default);
}

/// <summary>
/// Hears about RMM alerts and syncs, for workflows and notifications.
/// </summary>
public interface IRmmObserver
{
    /// <summary>An alert opened a ticket.</summary>
    /// <param name="alert">The alert.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task AlertRaisedAsync(RmmAlert alert, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>An alert cleared.</summary>
    /// <param name="alert">The alert.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task AlertClearedAsync(RmmAlert alert, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>A connection's devices were synced.</summary>
    /// <param name="connection">The connection.</param>
    /// <param name="result">The result.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task DevicesSyncedAsync(RmmConnection connection, RmmSyncResult result, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}

/// <summary>
/// Registers RMM providers and observers.
/// </summary>
public static class RmmProviderServiceCollectionExtensions
{
    /// <summary>
    /// Registers an RMM provider.
    /// </summary>
    /// <typeparam name="TProvider">The provider.</typeparam>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddRmmProvider<TProvider>(this IServiceCollection services)
        where TProvider : class, IRmmProvider
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<IRmmProvider, TProvider>());

        return services;
    }

    /// <summary>
    /// Registers an RMM observer.
    /// </summary>
    /// <typeparam name="TObserver">The observer.</typeparam>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddRmmObserver<TObserver>(this IServiceCollection services)
        where TObserver : class, IRmmObserver
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<IRmmObserver, TObserver>());

        return services;
    }
}
