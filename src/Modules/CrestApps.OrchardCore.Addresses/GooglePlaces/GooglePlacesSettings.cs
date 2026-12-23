using CrestApps.OrchardCore.Core.Security;

namespace CrestApps.OrchardCore.Addresses.GooglePlaces;

/// <summary>
/// The Google Places key address suggestions are asked for with, kept protected.
/// </summary>
public sealed class GooglePlacesSettings
{
    public const string ProtectionPurpose = "CrestApps.OrchardCore.Addresses.GooglePlaces.ApiKey";

    /// <summary>
    /// Gets or sets the protected API key.
    /// </summary>
    public string ApiKey { get; set; }

    /// <summary>
    /// Gets or sets the name of the Orchard Core secret that holds the API key. It wins over the protected value.
    /// </summary>
    public string ApiKeySecretName { get; set; }

    internal StoredSecret StoredApiKey
        => new(ApiKey, ApiKeySecretName);
}
