namespace CrestApps.OrchardCore.Integrations.Rmm;

/// <summary>
/// The names of the RMM integration: features, storage, record kinds, webhook names and recipe steps.
/// </summary>
public static class RmmConstants
{
    /// <summary>The YesSql collection of RMM records.</summary>
    public const string CollectionName = "Rmm";

    /// <summary>The name of the egress-guarded HTTP client RMM providers call their APIs with.</summary>
    public const string HttpClientName = "CrestApps.Rmm";

    /// <summary>The name of the provider webhook inbox and of its handler.</summary>
    public const string WebhookProviderName = "Rmm";

    /// <summary>The handler of RMM webhooks in the provider webhook inbox.</summary>
    public const string WebhookHandlerName = "Rmm.Alert";

    /// <summary>The route of a connection's webhook: <c>/rmm/webhooks/{connectionId}</c>.</summary>
    public const string WebhookPath = "rmm/webhooks/{connectionId}";

    /// <summary>The route name of the webhook endpoint.</summary>
    public const string WebhookRouteName = "RmmWebhook";

    /// <summary>The asset discovery source of RMM devices.</summary>
    public const string AssetSourceName = "Rmm";

    /// <summary>The agreement quantity source counting an account's RMM devices.</summary>
    public const string QuantitySourceKind = "RmmDevices";

    /// <summary>The data connection secret holding a connection's webhook key.</summary>
    public const string WebhookSecretName = "WebhookSecret";

    /// <summary>The ticket channel of tickets opened from alerts.</summary>
    public const string TicketChannel = "Rmm";

    /// <summary>The features.</summary>
    public static class Features
    {
        /// <summary>The RMM integration: connections, account mappings, devices and alerts.</summary>
        public const string Rmm = "CrestApps.OrchardCore.Integrations.Rmm";

        /// <summary>The NinjaOne provider.</summary>
        public const string NinjaOne = "CrestApps.OrchardCore.Integrations.Rmm.NinjaOne";
    }

    /// <summary>The record kinds.</summary>
    public static class RecordKinds
    {
        /// <summary>An RMM connection.</summary>
        public const string Connection = "RmmConnection";

        /// <summary>An account mapping.</summary>
        public const string AccountMapping = "RmmAccountMapping";

        /// <summary>An RMM alert.</summary>
        public const string Alert = "RmmAlert";

        /// <summary>An RMM device.</summary>
        public const string Device = "RmmDevice";
    }

    /// <summary>The recipe and deployment steps.</summary>
    public static class RecipeSteps
    {
        /// <summary>RMM connections.</summary>
        public const string Connections = "RmmConnections";

        /// <summary>Account mappings.</summary>
        public const string AccountMappings = "RmmAccountMappings";
    }
}
