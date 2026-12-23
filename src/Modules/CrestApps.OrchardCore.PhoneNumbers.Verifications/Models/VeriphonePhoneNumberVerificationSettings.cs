using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.PhoneNumbers.Core.Models;

namespace CrestApps.OrchardCore.PhoneNumbers.Verifications.Models;

/// <summary>
/// Site settings for the Veriphone phone number verification provider.
/// </summary>
public sealed class VeriphonePhoneNumberVerificationSettings : IPhoneNumberVerificationProviderSettings
{
    /// <summary>
    /// Gets or sets a value indicating whether the provider is enabled and available for selection.
    /// </summary>
    public bool IsEnabled { get; set; }

    /// <summary>
    /// Gets or sets the encrypted API key used to authenticate with Veriphone.
    /// </summary>
    public string ProtectedApiKey { get; set; }

    /// <summary>
    /// Gets or sets the name of the Orchard Core secret that holds the API key. It wins over the protected value.
    /// </summary>
    public string ApiKeySecretName { get; set; }

    internal StoredSecret StoredApiKey
        => new(ProtectedApiKey, ApiKeySecretName);
}
