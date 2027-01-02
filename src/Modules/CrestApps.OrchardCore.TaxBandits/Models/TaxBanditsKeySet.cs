using CrestApps.OrchardCore.Core.Security;

namespace CrestApps.OrchardCore.TaxBandits.Models;

/// <summary>
/// The keys of one TaxBandits console, the sandbox's or the live one's.
/// </summary>
public sealed class TaxBanditsKeySet
{
    /// <summary>
    /// Gets or sets the client id. It names the account and is not a credential.
    /// </summary>
    public string ClientId { get; set; }

    /// <summary>
    /// Gets or sets the protected client secret.
    /// </summary>
    public string ClientSecret { get; set; }

    /// <summary>
    /// Gets or sets the name of the Orchard Core secret that holds the client secret. It wins over the protected value.
    /// </summary>
    public string ClientSecretSecretName { get; set; }

    /// <summary>
    /// Gets or sets the protected user token.
    /// </summary>
    public string UserToken { get; set; }

    /// <summary>
    /// Gets or sets the name of the Orchard Core secret that holds the user token. It wins over the protected value.
    /// </summary>
    public string UserTokenSecretName { get; set; }

    internal StoredSecret StoredClientSecret
        => new(ClientSecret, ClientSecretSecretName);

    internal StoredSecret StoredUserToken
        => new(UserToken, UserTokenSecretName);

    /// <summary>
    /// Returns whether all three keys are set.
    /// </summary>
    /// <returns><see langword="true"/> when they are.</returns>
    public bool IsConfigured()
        => !string.IsNullOrWhiteSpace(ClientId) && StoredClientSecret.IsSet && StoredUserToken.IsSet;
}
