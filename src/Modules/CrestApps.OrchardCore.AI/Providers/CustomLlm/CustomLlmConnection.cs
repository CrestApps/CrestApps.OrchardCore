using CrestApps.Core.AI.Models;

namespace CrestApps.OrchardCore.AI.Providers.CustomLlm;

/// <summary>
/// The settings a custom LLM connection keeps at the top of its properties, by the names its client provider reads.
/// </summary>
internal static class CustomLlmConnection
{
    internal const string EndpointName = "Endpoint";
    internal const string ApiKeyName = "ApiKey";

    internal static bool IsCustomLlm(string source)
        => string.Equals(source, CustomLlmClientMarker.Name, StringComparison.OrdinalIgnoreCase);

    // Names are found in any letter case, as the client provider finds them.
    internal static string GetSetting(AIProviderConnection connection, string name)
        => connection.Properties?.LastOrDefault(property => string.Equals(property.Key, name, StringComparison.OrdinalIgnoreCase)).Value?.ToString();
}
