using System.Security.Claims;
using System.Text.Json;
using CrestApps.Core;
using CrestApps.Core.AI.Extensions;
using CrestApps.Core.AI.Models;
using CrestApps.Core.Security;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Chat.Interactions.Models;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Chat.Interactions.AI;

/// <summary>
/// What the chat interaction tools share: the signed-in caller, the interactions the Chat Interactions page lists to
/// that caller, and a summary of one interaction without its instructions or documents' contents.
/// </summary>
internal static class ChatInteractionToolSupport
{
    private static readonly JsonSerializerOptions _jsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    /// <summary>
    /// Gets the signed-in caller: the user the chat hubs publish through <see cref="IUserAccessor"/>, or the request's.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <returns>The caller, or <see langword="null"/> when nobody is signed in.</returns>
    public static ClaimsPrincipal GetCaller(IServiceProvider services)
    {
        var user = services.GetService<IUserAccessor>()?.User
            ?? services.GetService<IHttpContextAccessor>()?.HttpContext?.User;

        return user?.Identity?.IsAuthenticated == true ? user : null;
    }

    /// <summary>
    /// Checks a permission of the caller, with a resource.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="caller">The caller.</param>
    /// <param name="permission">The permission.</param>
    /// <param name="resource">The resource, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the caller holds the permission.</returns>
    public static async Task<bool> IsAuthorizedAsync(IServiceProvider services, ClaimsPrincipal caller, global::OrchardCore.Security.Permissions.Permission permission, object resource = null)
    {
        var authorizationService = services.GetService<IAuthorizationService>();

        return caller is not null && authorizationService is not null && await authorizationService.AuthorizeAsync(caller, permission, resource);
    }

    /// <summary>
    /// Whether an interaction is a session of the AI Profile Builder, which the builder lists and manages itself.
    /// </summary>
    /// <param name="interaction">The interaction.</param>
    /// <returns><see langword="true"/> for a Profile Builder session.</returns>
    public static bool IsProfileBuilderSession(ChatInteraction interaction)
        => interaction.Has<ProfileBuilderInteractionMetadata>();

    /// <summary>
    /// Describes an interaction for the model, with local times.
    /// </summary>
    /// <param name="interaction">The interaction.</param>
    /// <param name="localClock">The local clock.</param>
    /// <returns>The summary.</returns>
    public static async Task<object> SummarizeAsync(ChatInteraction interaction, ILocalClock localClock)
        => new
        {
            id = interaction.ItemId,
            title = string.IsNullOrWhiteSpace(interaction.Title) ? "Untitled" : interaction.Title,
            author = interaction.Author,
            created = await ToLocalAsync(localClock, interaction.CreatedUtc),
            modified = interaction.ModifiedUtc is null ? null : await ToLocalAsync(localClock, interaction.ModifiedUtc.Value),
            documents = interaction.Documents?.Select(document => document.FileName).Where(name => !string.IsNullOrEmpty(name)).ToArray() ?? [],
        };

    /// <summary>
    /// Serializes a tool result.
    /// </summary>
    /// <param name="value">The result.</param>
    /// <returns>The JSON.</returns>
    public static string Json(object value)
        => JsonSerializer.Serialize(value, _jsonOptions);

    private static async Task<string> ToLocalAsync(ILocalClock localClock, DateTime utc)
        => (await localClock.ConvertToLocalAsync(new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)))).ToString("yyyy-MM-dd HH:mm");
}

/// <summary>
/// Lists the caller's own chat interactions (ad-hoc chats with documents), newest first, as the Chat Interactions page
/// does for a person without the permission to list other people's. Profile Builder sessions are left out, as on the page.
/// </summary>
internal sealed class ListChatInteractionsTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "listChatInteractions";

    private const int MaxResults = 50;

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "query": {
          "type": "string",
          "description": "Only the interactions whose title contains this text."
        }
      },
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Lists your own chat interactions (ad-hoc chats with documents), newest first, with their documents' names.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object> { ["Strict"] = false };

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var services = arguments.Services;
        var caller = ChatInteractionToolSupport.GetCaller(services);

        if (!await ChatInteractionToolSupport.IsAuthorizedAsync(services, caller, AIPermissions.ListChatInteractions))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        arguments.TryGetFirstString("query", out var query);
        query = query?.Trim();

        var userId = caller.FindFirstValue(ClaimTypes.NameIdentifier);
        var interactions = (await services.GetRequiredService<ICatalogManager<ChatInteraction>>().GetAllAsync(cancellationToken))
            .Where(interaction => !ChatInteractionToolSupport.IsProfileBuilderSession(interaction))
            .Where(interaction => string.Equals(interaction.OwnerId, userId, StringComparison.OrdinalIgnoreCase))
            .Where(interaction => string.IsNullOrEmpty(query) || (interaction.Title ?? string.Empty).Contains(query, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(interaction => interaction.ModifiedUtc ?? interaction.CreatedUtc)
            .ToList();

        var localClock = services.GetRequiredService<ILocalClock>();
        var items = new List<object>();

        foreach (var interaction in interactions.Take(MaxResults))
        {
            items.Add(await ChatInteractionToolSupport.SummarizeAsync(interaction, localClock));
        }

        return ChatInteractionToolSupport.Json(new
        {
            total = interactions.Count,
            truncated = interactions.Count > MaxResults,
            interactions = items,
            timeZone = (await localClock.GetLocalTimeZoneAsync()).TimeZoneId,
        });
    }
}

/// <summary>
/// Deletes one of the caller's own chat interactions and its documents, as the Delete action of the Chat Interactions
/// page does: the permission to delete chat interactions, checked on the interaction.
/// </summary>
internal sealed class DeleteChatInteractionTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "deleteChatInteraction";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "interactionId": {
          "type": "string",
          "description": "The ID of the interaction, from listChatInteractions."
        }
      },
      "required": ["interactionId"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Deletes one of your own chat interactions and its documents. It cannot be undone.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object> { ["Strict"] = false };

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var services = arguments.Services;
        var caller = ChatInteractionToolSupport.GetCaller(services);

        if (caller is null)
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        if (!arguments.TryGetFirstString("interactionId", out var interactionId) || string.IsNullOrWhiteSpace(interactionId))
        {
            return "Nothing was deleted: give the interactionId. Use listChatInteractions to find it.";
        }

        var manager = services.GetRequiredService<ICatalogManager<ChatInteraction>>();
        var interaction = await manager.FindByIdAsync(interactionId.Trim(), cancellationToken);

        // Only the caller's own interactions; another person's is answered as missing, so the tool tells nothing about it.
        if (interaction is null ||
            ChatInteractionToolSupport.IsProfileBuilderSession(interaction) ||
            !string.Equals(interaction.OwnerId, caller.FindFirstValue(ClaimTypes.NameIdentifier), StringComparison.OrdinalIgnoreCase))
        {
            return $"Nothing was deleted: you have no chat interaction with the ID '{interactionId.Trim()}'. Use listChatInteractions to find it.";
        }

        if (!await ChatInteractionToolSupport.IsAuthorizedAsync(services, caller, AIPermissions.DeleteChatInteraction, interaction))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        if (!await manager.DeleteAsync(interaction, cancellationToken))
        {
            return "Nothing was deleted: the chat interaction could not be deleted. Delete it on the Chat Interactions page.";
        }

        return ChatInteractionToolSupport.Json(new
        {
            deleted = true,
            id = interaction.ItemId,
            title = interaction.Title,
            documentsRemoved = interaction.Documents?.Count ?? 0,
        });
    }
}
