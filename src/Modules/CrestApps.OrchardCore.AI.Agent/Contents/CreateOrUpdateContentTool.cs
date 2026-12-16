using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.AI.Extensions;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Handlers;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.Contents;
using Usr = OrchardCore.Users;
using YSession = YesSql.ISession;

namespace CrestApps.OrchardCore.AI.Agent.Contents;

/// <summary>
/// AI tool that performs create or update content operations.
/// </summary>
public sealed class CreateOrUpdateContentTool : AIFunction
{
    private const string ContentItemArgumentDescription = "The top-level Orchard Core content item to create or update. Can be a JSON object or a JSON-encoded string, but it must match the Orchard Core ContentItem JSON shape for the target content type. Before calling this function, call the 'getContentItemSchema' tool first whenever it is available and request the parent content type plus any nested content types you plan to include so the payload matches the current Orchard Core schema. If the item contains nested or contained content items, include them inside this parent payload instead of calling the function separately for each nested item. To perform an update, include a valid 'ContentItemId'.";

    /// <summary>
    /// The name constant.
    /// </summary>
    public const string TheName = "createOrUpdateContentItem";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    $$"""
    {
      "type": "object",
      "properties": {
        "contentItem": {
          "description": "{{ContentItemArgumentDescription}}"
        },
        "isDraft": {
          "type": "boolean",
          "description": "Indicates whether the content item should be saved as a draft. If set to false, the item will be published immediately."
        },
        "ownerUsername": {
          "type": "string",
          "description": "Optional. The username of the user who should own the content item. Used as a fallback when no user is authenticated."
        },
        "ownerUserId": {
          "type": "string",
          "description": "Optional. The user ID of the user who should own the content item. Used as a fallback when no user is authenticated."
        },
        "ownerEmail": {
          "type": "string",
          "description": "Optional. The email of the user who should own the content item. Used as a fallback when no user is authenticated."
        }
      },
      "required": [
        "contentItem",
        "isDraft"
      ],
      "additionalProperties": false
    }
    """);

    public override string Name => TheName;

    public override string Description
        =>
        $"""
        Creates a new content item or updates an existing one by creating a new version. {ContentItemToolGuidance.ContentSchemaInstruction}
        {ContentItemToolGuidance.NestedContentInstruction}
        Rejects payloads when the JSON does not match the expected Orchard Core content item structure.
        """;

    public override JsonElement JsonSchema => _jsonSchema;

    /// <summary>
    /// Gets the additional properties for the AI function, such as strict mode configuration.
    /// </summary>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object>
    {
        ["Strict"] = false,
    };

    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var caller = AgentToolAuthorization.GetCaller(arguments.Services);

        // Nobody signed in means no, before anything is read.
        if (caller is null)
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        var logger = arguments.Services.GetRequiredService<ILogger<CreateOrUpdateContentTool>>();
        var payloadAssistanceService = arguments.Services.GetRequiredService<IContentItemPayloadAssistanceService>();

        if (logger.IsEnabled(LogLevel.Debug))
        {
            logger.LogDebug("AI tool '{ToolName}' invoked.", TheName);
        }

        // Accept contentItem as either a JSON string or a JSON object.
        // Models often send an object even when the schema specifies string.
        string json;

        if (arguments.TryGetFirstString("contentItem", out var str))
        {
            json = str;
        }
        else if (arguments.TryGetFirst("contentItem", out var raw) && raw is JsonElement je && je.ValueKind == JsonValueKind.Object)
        {
            json = je.GetRawText();
        }

        else
        {
            logger.LogWarning("AI tool '{ToolName}': Unable to find a contentItem argument in the function arguments.", TheName);

            return "Unable to find a contentItem argument in the function arguments.";
        }

        if (!arguments.TryGetFirst<bool>("isDraft", out var isDraft))
        {
            isDraft = false;
        }

        // Use Utf8JsonReader + JsonDocument.ParseValue to read only the first complete
        // JSON value, ignoring any trailing characters the model may have appended.
        var bytes = Encoding.UTF8.GetBytes(json);

        var reader = new Utf8JsonReader(bytes);

        using var doc = JsonDocument.ParseValue(ref reader);

        var inputNode = JsonNode.Parse(doc.RootElement.GetRawText()) as JsonObject;

        if (inputNode is null)
        {
            logger.LogWarning("AI tool '{ToolName}': The contentItem argument must be a JSON object.", TheName);

            return "The contentItem argument must be a JSON object.";
        }

        var contentManager = arguments.Services.GetRequiredService<IContentManager>();
        var contentDefinitionManager = arguments.Services.GetRequiredService<IContentDefinitionManager>();
        var contentItemId = GetStringPropertyValue(inputNode, nameof(ContentItem.ContentItemId));
        var requestedContentType = GetStringPropertyValue(inputNode, nameof(ContentItem.ContentType));

        var (contentItem, refused) = await FindForUpdateAsync(arguments.Services, contentManager, contentItemId, isDraft);

        if (refused)
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        var resolvedContentType = contentItem?.ContentType ?? requestedContentType;

        if (contentItem is null)
        {
            if (string.IsNullOrEmpty(resolvedContentType))
            {
                logger.LogWarning("AI tool '{ToolName}': A Content type is required to create a new content item.", TheName);

                return "A Content type is required";
            }
        }

        var contentType = resolvedContentType;
        var contentDefinition = await contentDefinitionManager.GetTypeDefinitionAsync(contentType);

        if (contentDefinition is null)
        {
            logger.LogWarning("AI tool '{ToolName}': Invalid content type '{ContentType}'.", TheName, contentType);

            return $"Invalid content type '{contentType}'. In this is a new content type, first create content type definition then created the content item.";
        }

        // A new item is checked as the Create page checks it: on an item of that type owned by the caller, so the
        // permissions for the caller's own content count.
        if (contentItem is null && !await MayWriteAsync(arguments.Services, new ContentItem { ContentType = contentDefinition.Name, Owner = caller.FindFirstValue(ClaimTypes.NameIdentifier) }, isDraft))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        var payloadValidationResult = await payloadAssistanceService.ValidateAsync(
            contentDefinition,
            inputNode,
            cancellationToken);

        if (!payloadValidationResult.IsValid)
        {
            logger.LogWarning(
                "AI tool '{ToolName}': The content item JSON failed validation for '{ContentType}'. Messages: {Messages}. Unmapped paths: {Paths}.",
                TheName,
                contentDefinition.Name,
                string.Join(" | ", payloadValidationResult.Messages),
                payloadValidationResult.UnmappedPaths.Count == 0
                    ? "(none)"
                    : string.Join(", ", payloadValidationResult.UnmappedPaths));

            return await CreateIncorrectStructureResponseAsync(
                payloadAssistanceService,
                contentDefinition,
                payloadValidationResult,
                cancellationToken);
        }

        if (contentItem is null)
        {
            var contentItemPreparationService = arguments.Services.GetRequiredService<ContentItemPreparationService>();
            contentItem = await contentItemPreparationService.PrepareAsync(
                contentDefinition,
                inputNode,
                cancellationToken: cancellationToken);

            // When no user is authenticated, try to resolve an owner from optional parameters
            // so that contentItem.Owner is set correctly.
            await TrySetOwnerAsync(arguments, contentItem);

            if (!await MayWriteAsync(arguments.Services, contentItem, isDraft))
            {
                return AIToolCallerAuthorization.NotAllowedMessage;
            }

            var result = await contentManager.ValidateAsync(contentItem);

            if (!result.Succeeded)
            {
                logger.LogWarning("AI tool '{ToolName}': Unable to create content item due to validation errors: {Errors}.", TheName, string.Join(", ", result.Errors.Select(x => x.ErrorMessage)));

                return await CreateValidationFailureResponseAsync(
                    payloadAssistanceService,
                    contentDefinition,
                    "Unable to create the content item",
                    result.Errors.Select(x => x.ErrorMessage),
                    cancellationToken);
            }

            await contentManager.CreateAsync(contentItem, VersionOptions.Draft);
        }

        else
        {
            (contentItem, var result) = await UpdateDraftAsync(arguments.Services, contentManager, contentDefinition, inputNode, contentItem.ContentItemId, cancellationToken);

            if (!result.Succeeded)
            {
                logger.LogWarning("AI tool '{ToolName}': Unable to update content item due to validation errors: {Errors}.", TheName, string.Join("; ", result.Errors.Select(x => x.ErrorMessage)));

                return await CreateValidationFailureResponseAsync(
                    payloadAssistanceService,
                    contentDefinition,
                    "Unable to update the content item",
                    result.Errors.Select(x => x.ErrorMessage),
                    cancellationToken);
            }
        }

        string response;

        if (isDraft)
        {
            await contentManager.SaveDraftAsync(contentItem);

            response = $"A draft content item with id '{contentItem.ContentItemId}' was successfully saved.";
        }

        else
        {
            await contentManager.PublishAsync(contentItem);

            response = $"A content item with id '{contentItem.ContentItemId}' was successfully published.";
        }

        // Flush the changes to allow other tools to access it in the same function execution, such as a tool that generates a link to the content item after creation.
        var session = arguments.Services.GetRequiredService<YSession>();
        await session.FlushAsync(cancellationToken);

        response = await AppendLinksAsync(arguments.Services, contentManager, contentItem, response, logger);

        if (logger.IsEnabled(LogLevel.Debug))
        {
            logger.LogDebug("AI tool '{ToolName}' completed.", TheName);
        }

        return response;
    }

    // The caller edits the item, and publishes it unless it stays a draft. Orchard Core decides by the item, so an
    // author edits only their own content and a content type with its own permissions is honored.
    // The caller was authorized for the item as it is owned now, so the payload never changes who owns it: the merge would
    // otherwise take an Owner or Author from it.
    private static async Task<ContentItem> PrepareUpdateAsync(
        IServiceProvider services,
        ContentTypeDefinition contentDefinition,
        JsonObject inputNode,
        ContentItem contentItem,
        CancellationToken cancellationToken)
    {
        var owner = contentItem.Owner;
        var author = contentItem.Author;

        var prepared = await services.GetRequiredService<ContentItemPreparationService>().PrepareAsync(
            contentDefinition,
            inputNode,
            contentItem,
            cancellationToken);

        prepared.Owner = owner;
        prepared.Author = author;

        return prepared;
    }

    private static async Task<bool> MayWriteAsync(IServiceProvider services, ContentItem contentItem, bool isDraft)
        => await AIToolCallerAuthorization.IsAuthorizedAsync(services, CommonPermissions.EditContent, contentItem) &&
            (isDraft || await AIToolCallerAuthorization.IsAuthorizedAsync(services, CommonPermissions.PublishContent, contentItem));

    // Merges the payload into a draft and saves it, unless it is not valid: the content manager saves an update before it can
    // be validated, so a refused one is undone, or the draft would keep what the caller was just told is not allowed, for
    // them to publish next.
    private static async Task<(ContentItem ContentItem, ContentValidateResult Result)> UpdateDraftAsync(
        IServiceProvider services,
        IContentManager contentManager,
        ContentTypeDefinition contentDefinition,
        JsonObject inputNode,
        string contentItemId,
        CancellationToken cancellationToken)
    {
        // The tool calls of one chat message share this session. What earlier calls saved is written first, so a refused
        // change undoes only itself.
        var session = services.GetRequiredService<YSession>();
        await session.SaveChangesAsync(cancellationToken);

        // The content manager keeps the items it loaded before that, which the session no longer tracks.
        var contentManagerSession = services.GetService<IContentManagerSession>();
        contentManagerSession?.Clear();

        var draft = await contentManager.GetAsync(contentItemId, VersionOptions.DraftRequired);
        draft = await PrepareUpdateAsync(services, contentDefinition, inputNode, draft, cancellationToken);

        await contentManager.UpdateAsync(draft);

        var result = await contentManager.ValidateAsync(draft);

        if (!result.Succeeded)
        {
            // Reset, not canceled: a canceled session saves nothing more, and the rest of the chat message uses it.
            await session.ResetAsync();
            contentManagerSession?.Clear();
        }

        return (draft, result);
    }

    // Finds the item an update is for, its latest version, once the caller may edit it. Loading its draft is itself a write
    // (it adds one to a published item), so that waits until the payload is checked. No item with the id means a new item.
    private static async Task<(ContentItem ContentItem, bool Refused)> FindForUpdateAsync(
        IServiceProvider services,
        IContentManager contentManager,
        string contentItemId,
        bool isDraft)
    {
        var latest = string.IsNullOrWhiteSpace(contentItemId)
            ? null
            : await contentManager.GetAsync(contentItemId, VersionOptions.Latest);

        if (latest is null)
        {
            return (null, false);
        }

        if (!await MayWriteAsync(services, latest, isDraft))
        {
            return (null, true);
        }

        return (latest, false);
    }

    private static async Task<string> AppendLinksAsync(IServiceProvider services, IContentManager contentManager, ContentItem contentItem, string response, ILogger logger)
    {
        // HttpContext may be null when invoked from a background task (e.g., post-session processing).
        var httpContext = services.GetRequiredService<IHttpContextAccessor>().HttpContext;

        if (httpContext is null)
        {
            if (logger.IsEnabled(LogLevel.Debug))
            {
                logger.LogDebug("AI tool '{ToolName}': HttpContext is null (likely running in a background task). Skipping URI generation.", TheName);
            }

            return response;
        }

        var linkGenerator = services.GetRequiredService<LinkGenerator>();
        var metadata = await contentManager.PopulateAspectAsync<ContentItemMetadata>(contentItem);

        if (metadata.AdminRouteValues is not null)
        {
            response = $"""
            {response}
            The edit URI is: {linkGenerator.GetUriByRouteValues(httpContext, null, metadata.AdminRouteValues)}
            """;
        }

        if (metadata.DisplayRouteValues is not null)
        {
            response = $"""
            {response}
            The view URI is: {linkGenerator.GetUriByRouteValues(httpContext, null, metadata.DisplayRouteValues)}
            """;
        }

        return response;
    }

    private static string GetStringPropertyValue(JsonObject jsonObject, string propertyName)
    {
        ArgumentNullException.ThrowIfNull(jsonObject);

        foreach (var property in jsonObject)
        {
            if (string.Equals(property.Key, propertyName, StringComparison.OrdinalIgnoreCase))
            {
                return property.Value?.GetValue<string>();
            }
        }

        return null;
    }

    /// <summary>
    /// Attempts to resolve a content owner from optional tool parameters when no user is authenticated.
    /// This allows the AI model to specify who should own the content item when invoked from anonymous contexts.
    /// </summary>
    private static async Task TrySetOwnerAsync(AIFunctionArguments arguments, ContentItem contentItem)
    {
        // The caller the authorization check reads, so the owner set here is the person that check is made for.
        var principal = AIToolCallerAuthorization.GetCaller(arguments.Services);

        // A signed-in caller owns what they create, as in Orchard Core's editor, which sets the owner before it checks
        // that the caller may edit the new item.
        // The owner the payload names is never kept, so a caller can't create an item in someone else's name.
        if (AIToolCallerAuthorization.IsSignedIn(principal))
        {
            contentItem.Owner = principal.FindFirstValue(ClaimTypes.NameIdentifier);
            contentItem.Author = principal.Identity?.Name;

            return;
        }

        var userManager = arguments.Services.GetRequiredService<UserManager<Usr.IUser>>();

        Usr.IUser user = null;

        if (arguments.TryGetFirstString("ownerUserId", out var ownerUserId))
        {
            user = await userManager.FindByIdAsync(ownerUserId);
        }

        if (user is null && arguments.TryGetFirstString("ownerUsername", out var ownerUsername))
        {
            user = await userManager.FindByNameAsync(ownerUsername);
        }

        if (user is null && arguments.TryGetFirstString("ownerEmail", out var ownerEmail))
        {
            user = await userManager.FindByEmailAsync(ownerEmail);
        }

        if (user is not null)
        {
            contentItem.Owner = await userManager.GetUserIdAsync(user);
            contentItem.Author = user.UserName;
        }
    }

    private static async Task<string> CreateIncorrectStructureResponseAsync(
        IContentItemPayloadAssistanceService payloadAssistanceService,
        ContentTypeDefinition contentDefinition,
        ContentItemPayloadValidationResult validationResult,
        CancellationToken cancellationToken)
    {
        var details = new List<string>(validationResult.Messages);
        var guidance = validationResult.Guidance;

        if (validationResult.UnmappedPaths.Count > 0)
        {
            details.Add($"Unmapped or misplaced paths: {string.Join(", ", validationResult.UnmappedPaths)}.");
        }

        if (string.IsNullOrWhiteSpace(guidance))
        {
            guidance = await payloadAssistanceService.GetGuidanceAsync(contentDefinition, cancellationToken);
        }

        return
        $"""
        The provided content item JSON could not be mapped completely.
        This usually means the JSON shape does not match the Orchard Core content item structure for '{contentDefinition.Name}'.
        {string.Join(Environment.NewLine, details)}
        Please call the function again using the valid structure shown below. When a JSON schema is provided, treat it as the contract for the retry payload.

        {ContentItemToolGuidance.EnsureNestedContentInstruction(guidance)}
        """;
    }

    private static async Task<string> CreateValidationFailureResponseAsync(
        IContentItemPayloadAssistanceService payloadAssistanceService,
        ContentTypeDefinition contentDefinition,
        string operation,
        IEnumerable<string> errors,
        CancellationToken cancellationToken)
    {
        var guidance = await payloadAssistanceService.GetGuidanceAsync(contentDefinition, cancellationToken);

        return
        $"""
        {operation} due to the following errors: {string.Join(", ", errors)}.

        {ContentItemToolGuidance.EnsureNestedContentInstruction(guidance)}
        """;
    }
}
