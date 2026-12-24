using OrchardCore.Indexing.Core;

namespace CrestApps.OrchardCore.AI.Core;

/// <summary>
/// Contains constant values for AI.
/// </summary>
public static class AIConstants
{
    public const string DefaultBlankMessage = "AI drew blank and no message was generated!";

    public const string DefaultBlankSessionTitle = "Untitled";

    public const string ConnectionProtectorName = "AIProviderConnection";

    public const string AISettingsGroupId = "ai-settings";

    /// <summary>
    /// The rate-limit groups of the AI endpoints other programs call. When Orchard Core's Rate Limits feature is on,
    /// each has a generous built-in limit per caller (the API key or signed-in user, otherwise the IP address), and a
    /// tenant's own Group policies can target them by name.
    /// </summary>
    public static class RateLimitGroups
    {
        /// <summary>
        /// The MCP server, at <c>/mcp</c>.
        /// </summary>
        public const string McpServer = "ai-mcp-server";

        /// <summary>
        /// The A2A host, at <c>/a2a</c>.
        /// </summary>
        public const string A2AHost = "ai-a2a-host";

        /// <summary>
        /// The chat API: the completion routes under <c>api/ai/completion</c> and the AG-UI endpoint <c>api/ai/v1/agui</c>.
        /// </summary>
        public const string ChatApi = "ai-chat-api";

        /// <summary>
        /// The calls a caller may make to each group in a minute by default.
        /// </summary>
        public const int RequestsPerMinute = 600;
    }

    /// <summary>
    /// The client name of the deployment provider that answers speech with speech by chaining a
    /// speech-to-text deployment, a chat deployment, and a text-to-speech deployment. A deployment created
    /// under this provider owns no connection of its own; it only names the three deployments to chain.
    /// </summary>
    public const string CascadedRealtimeClientName = "CascadedRealtime";

    /// <summary>
    /// Represents the feature.
    /// </summary>
    public static class Feature
    {
        /// <summary>
        /// The AI feature. Use <see cref="AIFeatureIds.Area"/>, which every module can reach.
        /// </summary>
        [Obsolete("Use AIFeatureIds.Area, which every module can reach. This alias will be removed in a future version.")]
        public const string Area = AIFeatureIds.Area;

        public const string ConnectionManagement = "CrestApps.OrchardCore.AI.ConnectionManagement";

        public const string ToolInstances = "CrestApps.OrchardCore.AI.ToolInstances";

        public const string Personas = "CrestApps.OrchardCore.AI.Personas";

        /// <summary>
        /// The Orchard Core AI Agent feature. Use <see cref="AIFeatureIds.Agent"/>, which every module can reach.
        /// </summary>
        [Obsolete("Use AIFeatureIds.Agent, which every module can reach. This alias will be removed in a future version.")]
        public const string OrchardCoreAIAgent = AIFeatureIds.Agent;

        public const string ChatCore = "CrestApps.OrchardCore.AI.Chat.Core";

        public const string Chat = "CrestApps.OrchardCore.AI.Chat";

        public const string DataSources = "CrestApps.OrchardCore.AI.DataSources";

        public const string DataSourceElasticsearch = "CrestApps.OrchardCore.AI.DataSources.Elasticsearch";

        public const string DataSourceAzureAI = "CrestApps.OrchardCore.AI.DataSources.AzureAI";

        public const string DataSourcePostgreSQL = "CrestApps.OrchardCore.AI.DataSources.PostgreSQL";

        public const string DataSourceMongoDB = "CrestApps.OrchardCore.AI.DataSources.MongoDB";

        public const string ChatApi = "CrestApps.OrchardCore.AI.Chat.Api";

        public const string ProfileDocuments = "CrestApps.OrchardCore.AI.Documents.Profiles";

        public const string ChatAdminWidget = "CrestApps.OrchardCore.AI.Chat.AdminWidget";

        public const string ChatCopilot = "CrestApps.OrchardCore.AI.Chat.Copilot";

        public const string ChatClaude = "CrestApps.OrchardCore.AI.Chat.Claude";

        public const string ChatSessionDocuments = "CrestApps.OrchardCore.AI.Documents.ChatSessions";

        public const string ChatAnalytics = "CrestApps.OrchardCore.AI.Chat.Analytics";

        public const string UsageAnalytics = "CrestApps.OrchardCore.AI.UsageAnalytics";

        public const string Quality = "CrestApps.OrchardCore.AI.Quality";

        public const string Webhooks = "CrestApps.OrchardCore.AI.Webhooks";

        public const string CustomLlm = "CrestApps.OrchardCore.AI.CustomLlm";

        /// <summary>
        /// The Agent-to-Agent client feature. The module keeps its own constant; this one is for code that cannot
        /// reference the module.
        /// </summary>
        public const string A2A = "CrestApps.OrchardCore.AI.A2A";

        /// <summary>
        /// The chat interactions feature, for code that does not reference the chat interactions projects.
        /// </summary>
        public const string ChatInteractions = "CrestApps.OrchardCore.AI.Chat.Interactions";
    }

    /// <summary>
    /// Gets the task type identifier for AI documents indexing.
    /// </summary>
    public static readonly string AIDocumentsIndexingTaskType = "AIDocuments";

    /// <summary>
    /// Represents the document reference types.
    /// </summary>
    public static class DocumentReferenceTypes
    {
        public const string Profile = "profile";

        public const string ProfileTemplate = "profile-template";

        public const string ChatInteraction = "chat-interaction";

        public const string ChatSession = "chat-session";
    }

    /// <summary>
    /// Represents the data source reference types.
    /// </summary>
    public static class DataSourceReferenceTypes
    {
        /// <summary>
        /// Reference type for content items indexed by OrchardCore.
        /// Matches <c>IndexingConstants.ContentsIndexSource</c>.
        /// </summary>
        public const string Content = IndexingConstants.ContentsIndexSource;

        /// <summary>
        /// Reference type for uploaded documents in chat interactions or profiles.
        /// </summary>
        public const string Document = "Document";
    }

    /// <summary>
    /// Represents the route names.
    /// </summary>
    public static class RouteNames
    {
        public const string AICompletionRoute = "AIChatCompletion";

        public const string AIUtilityCompletionRouteName = "AIUtilityCompletion";

        public const string AIChatSessionRouteName = "AIChatSession";

        public const string GetDeploymentsByConnectionRouteName = "GetDeploymentsByConnection";

        public const string GetConnectionsByProviderRouteName = "GetConnectionsByProvider";

        public const string ChatInteractionUploadDocument = "ChatInteractionUploadDocument";

        public const string ChatInteractionRemoveDocument = "ChatInteractionRemoveDocument";

        public const string ChatSessionUploadDocument = "ChatSessionUploadDocument";

        public const string ChatSessionRemoveDocument = "ChatSessionRemoveDocument";

        public const string GetVoices = "AIApiGetVoices";
    }
}
