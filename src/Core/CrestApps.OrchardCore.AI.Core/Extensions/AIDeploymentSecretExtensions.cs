using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.Core.Security;

namespace CrestApps.OrchardCore.AI.Core.Extensions;

/// <summary>
/// Reads and writes the API key of a deployment that holds its own connection, such as Azure Speech, ElevenLabs or
/// Cartesia. CrestApps.Core reads the key at the top of the deployment's properties.
/// </summary>
public static class AIDeploymentSecretExtensions
{
    /// <summary>
    /// The name of the property that holds the protected API key of a deployment.
    /// </summary>
    public const string ApiKeyProperty = "ApiKey";

    /// <summary>
    /// Returns the API key of the deployment as it is stored.
    /// </summary>
    /// <param name="deployment">The deployment.</param>
    public static StoredSecret GetStoredApiKey(this AIDeployment deployment)
    {
        ArgumentNullException.ThrowIfNull(deployment);

        return deployment.Properties is null
            ? default
            : deployment.GetStoredSecret(ApiKeyProperty, deployment.Properties.TryGetValue(ApiKeyProperty, out var value) ? value?.ToString() : null);
    }

    /// <summary>
    /// Stores the API key of the deployment.
    /// </summary>
    /// <param name="deployment">The deployment.</param>
    /// <param name="apiKey">The API key to store.</param>
    public static void SetStoredApiKey(this AIDeployment deployment, StoredSecret apiKey)
    {
        ArgumentNullException.ThrowIfNull(deployment);

        deployment.Properties ??= new Dictionary<string, object>();

        if (string.IsNullOrEmpty(apiKey.ProtectedValue))
        {
            deployment.Properties.Remove(ApiKeyProperty);
        }
        else
        {
            deployment.Properties[ApiKeyProperty] = apiKey.ProtectedValue;
        }

        deployment.SetSecretName(ApiKeyProperty, apiKey.SecretName);
    }
}
