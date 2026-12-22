using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.DataConnectors.Models;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Secrets;

namespace CrestApps.OrchardCore.DataConnectors.Services;

/// <summary>
/// Protects the secrets of data connections with the tenant's data protection keys, and reads them back for a
/// connector.
/// </summary>
public interface IDataConnectionSecretManager
{
    /// <summary>
    /// Stores a secret on a connection, protected. An empty value leaves the stored secret as it was.
    /// </summary>
    /// <param name="connection">The connection.</param>
    /// <param name="name">The secret's name.</param>
    /// <param name="value">The secret in clear text.</param>
    void Set(DataConnection connection, string name, string value);

    /// <summary>
    /// Applies what the connection editor posted for a secret: a new value, or the name of an Orchard Core secret. A blank
    /// value leaves the stored secret as it was.
    /// </summary>
    /// <param name="connection">The connection.</param>
    /// <param name="name">The secret's name.</param>
    /// <param name="posted">The posted secret.</param>
    /// <param name="modelState">The model state that receives the validation errors.</param>
    /// <param name="htmlFieldName">The full HTML field name of the secret.</param>
    /// <param name="trim">Whether white space around a new value is removed.</param>
    /// <param name="remove">Whether the user asked to remove the stored secret.</param>
    Task ApplyAsync(DataConnection connection, string name, SecretInputViewModel posted, ModelStateDictionary modelState, string htmlFieldName, bool trim = true, bool remove = false);

    /// <summary>
    /// Makes a connection use an Orchard Core secret.
    /// </summary>
    /// <param name="connection">The connection.</param>
    /// <param name="name">The secret's name on the connection.</param>
    /// <param name="secretName">The name of the Orchard Core secret. An empty value leaves the stored secret as it was.</param>
    void SetReference(DataConnection connection, string name, string secretName);

    /// <summary>
    /// Returns how a connection stores a secret.
    /// </summary>
    /// <param name="connection">The connection.</param>
    /// <param name="name">The secret's name.</param>
    StoredSecret GetStored(DataConnection connection, string name);

    /// <summary>
    /// Removes a secret from a connection.
    /// </summary>
    /// <param name="connection">The connection.</param>
    /// <param name="name">The secret's name.</param>
    void Remove(DataConnection connection, string name);

    /// <summary>
    /// Returns whether a connection stores a secret.
    /// </summary>
    /// <param name="connection">The connection.</param>
    /// <param name="name">The secret's name.</param>
    /// <returns><see langword="true"/> when the secret is stored.</returns>
    bool Has(DataConnection connection, string name);

    /// <summary>
    /// Returns the reader a connector uses to read the connection's secrets.
    /// </summary>
    /// <param name="connection">The connection.</param>
    /// <returns>The reader.</returns>
    IDataConnectorSecrets CreateReader(DataConnection connection);
}

internal sealed class DataConnectionSecretManager : IDataConnectionSecretManager
{
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger _logger;

    public DataConnectionSecretManager(
        IServiceProvider serviceProvider,
        ILogger<DataConnectionSecretManager> logger)
    {
        _serviceProvider = serviceProvider;
        _logger = logger;
    }

    public void Set(DataConnection connection, string name, string value)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentException.ThrowIfNullOrEmpty(name);

        if (string.IsNullOrEmpty(value))
        {
            return;
        }

        connection.Secrets ??= new(StringComparer.OrdinalIgnoreCase);
        connection.Secrets[name] = _serviceProvider.GetRequiredService<IDataProtectionProvider>().ProtectSetting(DataConnectorConstants.SecretsProtectionPurpose, value);
        connection.SecretNames?.Remove(name);
    }

    public async Task ApplyAsync(DataConnection connection, string name, SecretInputViewModel posted, ModelStateDictionary modelState, string htmlFieldName, bool trim = true, bool remove = false)
    {
        var (value, secretName) = await _serviceProvider.ApplySecretAsync(
            DataConnectorConstants.SecretsProtectionPurpose,
            GetStored(connection, name),
            posted,
            modelState,
            htmlFieldName,
            remove,
            trim);

        Remove(connection, name);

        if (!string.IsNullOrEmpty(value))
        {
            connection.Secrets ??= new(StringComparer.OrdinalIgnoreCase);
            connection.Secrets[name] = value;
        }

        SetReference(connection, name, secretName);
    }

    public void SetReference(DataConnection connection, string name, string secretName)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentException.ThrowIfNullOrEmpty(name);

        if (string.IsNullOrWhiteSpace(secretName))
        {
            return;
        }

        connection.SecretNames ??= new(StringComparer.OrdinalIgnoreCase);
        connection.SecretNames[name] = secretName.Trim();

        // The secret replaces the value the connection held before.
        connection.Secrets?.Remove(name);
    }

    public StoredSecret GetStored(DataConnection connection, string name)
    {
        ArgumentNullException.ThrowIfNull(connection);

        return string.IsNullOrEmpty(name)
            ? default
            : new StoredSecret(connection.Secrets?.GetValueOrDefault(name), connection.SecretNames?.GetValueOrDefault(name));
    }

    public void Remove(DataConnection connection, string name)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentException.ThrowIfNullOrEmpty(name);

        connection.Secrets?.Remove(name);
        connection.SecretNames?.Remove(name);
    }

    public bool Has(DataConnection connection, string name)
        => GetStored(connection, name).IsSet;

    public IDataConnectorSecrets CreateReader(DataConnection connection)
    {
        ArgumentNullException.ThrowIfNull(connection);

        return new Reader(this, connection);
    }

    private string Read(DataConnection connection, string name)
        => _serviceProvider.ReadSecret(DataConnectorConstants.SecretsProtectionPurpose, GetStored(connection, name), _logger);

    private sealed class Reader : IDataConnectorSecrets
    {
        private readonly DataConnectionSecretManager _manager;
        private readonly DataConnection _connection;

        public Reader(DataConnectionSecretManager manager, DataConnection connection)
        {
            _manager = manager;
            _connection = connection;
        }

        public string Get(string name)
            => string.IsNullOrEmpty(name) ? null : _manager.Read(_connection, name);
    }
}
