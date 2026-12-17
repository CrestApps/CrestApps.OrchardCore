using CrestApps.OrchardCore.Core.Security;

namespace CrestApps.OrchardCore.Asterisk.Models;

/// <summary>
/// Represents the tenant-configured Asterisk provider site settings.
/// </summary>
public sealed class AsteriskSettings : AsteriskConnectionSettings
{
    /// <summary>
    /// Gets or sets a value indicating whether the tenant-configured Asterisk provider is enabled.
    /// </summary>
    public bool IsEnabled { get; set; }

    /// <summary>
    /// Gets or sets the protected ARI password. The value is stored encrypted using the data protection provider.
    /// </summary>
    public string Password { get; set; }

    /// <summary>
    /// Gets or sets the name of the Orchard Core secret that holds the ARI password. It wins over the protected value.
    /// </summary>
    public string PasswordSecretName { get; set; }

    /// <summary>
    /// Gets or sets the name of the Orchard Core secret that holds the coturn REST shared secret. It wins over the protected value.
    /// </summary>
    public string TurnSharedSecretSecretName { get; set; }

    /// <summary>
    /// Gets or sets the name of the Orchard Core secret that holds the PJSIP Realtime connection string. It wins over the protected value.
    /// </summary>
    public string PjsipRealtimeConnectionStringSecretName { get; set; }

    internal StoredSecret StoredPassword
        => new(Password, PasswordSecretName);

    internal StoredSecret StoredTurnSharedSecret
        => new(TurnSharedSecret, TurnSharedSecretSecretName);

    internal StoredSecret StoredPjsipRealtimeConnectionString
        => new(PjsipRealtimeConnectionString, PjsipRealtimeConnectionStringSecretName);
}
