using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.AI.Extensions;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Agent.ContentTypes;
using CrestApps.OrchardCore.AI.Agent.SiteBuilding;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.AspNetCore.Authorization;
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

namespace CrestApps.OrchardCore.AI.Agent.Contents;

/// <summary>
/// AI tool that performs create or update content operations.
/// </summary>
public sealed class CreateOrUpdateContentTool : AIFunction
{
    private const string ContentItemArgumentDescription = "The top-level Orchard Core content item to create or update. Send the JSON object itself, not text that holds JSON. It must match the Orchard Core ContentItem JSON shape for the target content type. Before calling this function, call the 'getContentItemSchema' tool first whenever it is available and request the parent content type plus any nested content types you plan to include so the payload matches the current Orchard Core schema. If the item contains nested or contained content items, include them inside this parent payload instead of calling the function separately for each nested item. To perform an update, include a valid 'ContentItemId'.";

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
        "listContentItemId": {
          "type": "string",
          "description": "Optional. The ID of the content item whose list the item goes in, such as the Events page for an event. That item's content type needs a List part (ListPart) that takes this content type. The list shows its published items."
        },
        "createAnother": {
          "type": "boolean",
          "description": "Optional. A new item with the content type and title of an existing one is refused, because it is usually the same item sent twice. Set this to true only when the site needs both."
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

        // An existing item is looked up on its latest version. Its draft is asked for only after every check: asking for a
        // required draft already queues a new version to be saved.
        var existing = string.IsNullOrWhiteSpace(contentItemId)
            ? null
            : await contentManager.GetAsync(contentItemId, VersionOptions.Latest);

        var resolvedContentType = existing?.ContentType ?? requestedContentType;

        if (existing is null)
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

        if (arguments.TryGetFirstString("listContentItemId", out var listContentItemId) &&
            await ContentItemListMembership.SetAsync(arguments.Services, inputNode, contentDefinition.Name, existing, listContentItemId, cancellationToken) is { } listError)
        {
            logger.LogWarning("AI tool '{ToolName}': The content item cannot be put in the list: {Reason}", TheName, listError.SanitizeLogValue());

            return $"Nothing was saved: {listError}";
        }

        if (await ContentItemPayloadRules.GetErrorAsync(contentDefinitionManager, contentDefinition, inputNode) is { } payloadError)
        {
            logger.LogWarning("AI tool '{ToolName}': The content item JSON for '{ContentType}' was refused: {Reason}", TheName, contentDefinition.Name, payloadError.SanitizeLogValue());

            return payloadError;
        }

        var payloadValidationResult = await payloadAssistanceService.ValidateAsync(
            contentDefinition,
            inputNode,
            cancellationToken);

        if (!payloadValidationResult.IsValid)
        {
            return await CreateIncorrectStructureResponseAsync(
                payloadAssistanceService,
                contentDefinition,
                payloadValidationResult,
                logger,
                cancellationToken);
        }

        if (await ContentItemDates.ToUtcAsync(arguments.Services, inputNode, contentDefinition.Name) is { } dateError)
        {
            logger.LogWarning("AI tool '{ToolName}': A date of the '{ContentType}' content item cannot be read.", TheName, contentDefinition.Name);

            return dateError;
        }

        // Read before the item is prepared, which can change the JSON.
        var htmlNote = await SanitizedHtmlCheck.GetNoteAsync(arguments.Services, inputNode, contentDefinition.Name);

        var contentItemPreparationService = arguments.Services.GetRequiredService<ContentItemPreparationService>();
        var nestedItemError = await contentItemPreparationService.GetErrorAsync(contentDefinition, inputNode, cancellationToken);

        if (nestedItemError is not null)
        {
            logger.LogWarning("AI tool '{ToolName}': The nested items cannot be saved: {Error}", TheName, nestedItemError);

            return $"Nothing was saved: {nestedItemError}";
        }

        // The change is made to a copy first, so a refusal leaves nothing behind: no draft and no change.
        var copy = await contentItemPreparationService.PrepareCopyAsync(contentDefinition, inputNode, existing, cancellationToken);

        if (!await ContentItemEditAuthorization.MaySaveAsync(arguments.Services, copy, existing, isDraft))
        {
            return Refuse(logger, contentDefinition);
        }

        if (existing is null)
        {
            await TrySetOwnerAsync(arguments, copy);
        }

        var operation = existing is null
            ? "Unable to create the content item"
            : "Unable to update the content item";
        var error = await GetValidationErrorAsync(arguments.Services, contentDefinition, copy, operation, logger, cancellationToken);

        if (error is not null)
        {
            var advice = await NumericFieldScale.GetAdviceAsync(contentDefinitionManager, inputNode, contentDefinition.Name);

            return advice is null ? error : $"{advice}{Environment.NewLine}{error}";
        }

        if (existing is null &&
            !arguments.GetFirstValueOrDefault("createAnother", false) &&
            await ContentItemDuplicate.FindAsync(arguments.Services, copy, cancellationToken) is { } duplicate)
        {
            logger.LogWarning("AI tool '{ToolName}': A '{ContentType}' content item with the same title exists.", TheName, contentDefinition.Name);

            return duplicate;
        }

        ContentItem contentItem;

        if (existing is null)
        {
            // The content items of their own that the payload names get their change in a draft, which has to be undone when the
            // new item can't be saved after all.
            await ContentItemChange.SaveEarlierWorkAsync(arguments.Services, cancellationToken);

            contentItem = await contentItemPreparationService.PrepareAsync(
                contentDefinition,
                inputNode,
                cancellationToken: cancellationToken);

            // When no user is authenticated, try to resolve an owner from optional parameters
            // so that contentItem.Owner is set correctly.
            await TrySetOwnerAsync(arguments, contentItem);

            // A handler can also complete the content item while it validates it.
            error = await GetValidationErrorAsync(arguments.Services, contentDefinition, contentItem, operation, logger, cancellationToken);

            if (error is not null)
            {
                await ContentItemChange.UndoAsync(arguments.Services);

                return error;
            }

            await contentManager.CreateAsync(contentItem, VersionOptions.Draft);
        }

        else
        {
            // The handlers of the update can still make the content item invalid. Nothing of the change is kept then.
            (contentItem, var result) = await ContentItemChange.ApplyAsync(
                arguments.Services,
                existing.ContentItemId,
                draft => contentItemPreparationService.PrepareAsync(contentDefinition, inputNode, draft, cancellationToken),
                cancellationToken: cancellationToken);

            if (contentItem is null)
            {
                return $"Nothing was saved: no content item with the ID '{contentItemId}' was found.";
            }

            if (!result.Succeeded)
            {
                return await CreateValidationErrorAsync(arguments.Services, contentDefinition, result, operation, logger, cancellationToken);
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
            response = await contentManager.PublishAsync(contentItem)
                ? $"A content item with id '{contentItem.ContentItemId}' was successfully published."
                : $"The content item with id '{contentItem.ContentItemId}' was saved but not published: {ContentItemChange.NotPublishedMessage}.";
        }

        // The next tool call of the message finds the item, such as one that puts it in a menu, and a published page answers.
        await AgentToolSession.CommitAsync(arguments, cancellationToken);

        response = await AddLinksAsync(arguments.Services, contentManager, contentItem, response, logger);

        response = AddNotes(response, DescribeVisibility(contentItem, contentDefinition), htmlNote);

        if (logger.IsEnabled(LogLevel.Debug))
        {
            logger.LogDebug("AI tool '{ToolName}' completed.", TheName);
        }

        return response;
    }

    private static string AddNotes(string response, params IEnumerable<string> notes)
        => string.Join(Environment.NewLine, notes.Where(note => note is not null).Prepend(response));

    // The model that saved it reports it as part of the site, so it is told when visitors won't see it.
    private static string DescribeVisibility(ContentItem contentItem, ContentTypeDefinition contentDefinition)
        => ContentItemVisibility.NeedsAPlace(contentDefinition) && !ContentItemVisibility.IsInList(contentItem)
            ? $"This item has no page and is in no list. When visitors should see it, put it in the list of a page with listContentItemId. Without one, only a section of a design's home page or a template that names '{contentDefinition.Name}' shows it."
            : ContentItemVisibility.HasOnlyTitle(contentItem, contentDefinition)
                ? $"Visitors see only the title on this page so far. {SiteWorkReview.HowToFill}"
                : null;

    private static async Task<string> AddLinksAsync(IServiceProvider services, IContentManager contentManager, ContentItem contentItem, string response, ILogger logger)
    {
        // HttpContext may be null when invoked from a background task (e.g., post-session processing).
        var httpContextAccessor = services.GetRequiredService<IHttpContextAccessor>();
        var httpContext = httpContextAccessor.HttpContext;

        if (httpContext is not null)
        {
            var linkGenerator = services.GetRequiredService<LinkGenerator>();
            var metadata = await contentManager.PopulateAspectAsync<ContentItemMetadata>(contentItem);

            if (metadata.AdminRouteValues is not null)
            {
                response = $"""
                {response}
                The edit URI is: {linkGenerator.GetUriByRouteValues(httpContext, null, metadata.AdminRouteValues)}
                """;
            }

            if (!contentItem.Published)
            {
                response = $"""
                {response}
                The preview URI of the draft, which visitors cannot open, is: {ContentItemPreviewLink.GetUri(httpContext.Request, contentItem.ContentItemId)}
                """;
            }
            else if (metadata.DisplayRouteValues is not null)
            {
                response = $"""
                {response}
                The view URI is: {linkGenerator.GetUriByRouteValues(httpContext, null, metadata.DisplayRouteValues)}
                """;
            }
        }
        else if (logger.IsEnabled(LogLevel.Debug))
        {
            logger.LogDebug("AI tool '{ToolName}': HttpContext is null (likely running in a background task). Skipping URI generation.", TheName);
        }

        return response;
    }

    private static string Refuse(ILogger logger, ContentTypeDefinition contentDefinition)
    {
        logger.LogWarning("AI tool '{ToolName}': The caller may not save the '{ContentType}' content item with the given content.", TheName, contentDefinition.Name);

        return ContentItemEditAuthorization.Refusal;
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
    /// Sets the owner of a new content item. When the tool's caller is the person of the request, Orchard Core's content
    /// handlers make them the owner. Otherwise (a visitor, or work that runs as a service identity, such as a
    /// post-session task a staff member's click started) the owner comes only from the optional tool parameters, and
    /// never from the person of the request.
    /// </summary>
    private static async Task TrySetOwnerAsync(AIFunctionArguments arguments, ContentItem contentItem)
    {
        var httpContextAccessor = arguments.Services.GetRequiredService<IHttpContextAccessor>();
        var principal = httpContextAccessor.HttpContext?.User;
        var callerPrincipal = AIModuleTools.GetCaller(arguments.Services);
        var callerIsTheRequestsPerson = IsTheRequestsPerson(AIToolCallerPrincipal.GetCaller(callerPrincipal), principal);

        if (callerIsTheRequestsPerson)
        {
            return;
        }

        if (principal?.Identity?.IsAuthenticated == true)
        {
            // Orchard Core made the person of the request the owner, and fills an empty owner with them on create: an
            // empty value keeps them out.
            contentItem.Owner = string.Empty;
            contentItem.Author = string.Empty;
        }

        // The model may name an owner only for a caller who may change the owner of this item, as the owner editor of
        // the edit page requires; otherwise a prompt could hand the item to anyone.
        if (!await MayChangeOwnerAsync(arguments.Services, callerPrincipal, contentItem))
        {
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

    /// <summary>
    /// Determines whether the caller of the tool may change the owner of a content item: it may edit the item and edit its
    /// owner.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="caller">The caller of the tool.</param>
    /// <param name="contentItem">The content item.</param>
    /// <returns><see langword="true"/> when the caller may change the owner.</returns>
    internal static async Task<bool> MayChangeOwnerAsync(IServiceProvider services, ClaimsPrincipal caller, ContentItem contentItem)
    {
        if (caller is null)
        {
            return false;
        }

        var authorizationService = services.GetRequiredService<IAuthorizationService>();

        return await authorizationService.AuthorizeAsync(caller, CommonPermissions.EditContentOwner, contentItem) &&
            await authorizationService.AuthorizeAsync(caller, CommonPermissions.EditContent, contentItem);
    }

    /// <summary>
    /// Determines whether the gated caller of the tool is the signed-in person of the request.
    /// </summary>
    /// <param name="caller">The caller of the tool.</param>
    /// <param name="requestPrincipal">The principal of the request.</param>
    /// <returns><see langword="true"/> when they are the same signed-in person.</returns>
    internal static bool IsTheRequestsPerson(AIToolCaller caller, ClaimsPrincipal requestPrincipal)
    {
        if (caller?.Trust != AIToolCallerTrust.User || requestPrincipal?.Identity?.IsAuthenticated != true)
        {
            return false;
        }

        var callerId = caller.Principal?.FindFirst(ClaimTypes.NameIdentifier)?.Value;

        return !string.IsNullOrEmpty(callerId) &&
            string.Equals(callerId, requestPrincipal.FindFirst(ClaimTypes.NameIdentifier)?.Value, StringComparison.Ordinal);
    }

    private static async Task<string> CreateIncorrectStructureResponseAsync(
        IContentItemPayloadAssistanceService payloadAssistanceService,
        ContentTypeDefinition contentDefinition,
        ContentItemPayloadValidationResult validationResult,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        logger.LogWarning(
            "AI tool '{ToolName}': The content item JSON failed validation for '{ContentType}'. Messages: {Messages}. Unmapped paths: {Paths}.",
            TheName,
            contentDefinition.Name,
            string.Join(" | ", validationResult.Messages),
            validationResult.UnmappedPaths.Count == 0
                ? "(none)"
                : string.Join(", ", validationResult.UnmappedPaths));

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

    private static async Task<string> GetValidationErrorAsync(
        IServiceProvider services,
        ContentTypeDefinition contentDefinition,
        ContentItem contentItem,
        string operation,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        var result = await services.GetRequiredService<IContentManager>().ValidateAsync(contentItem);

        return result.Succeeded ? null : await CreateValidationErrorAsync(services, contentDefinition, result, operation, logger, cancellationToken);
    }

    private static async Task<string> CreateValidationErrorAsync(
        IServiceProvider services,
        ContentTypeDefinition contentDefinition,
        ContentValidateResult result,
        string operation,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        var errors = string.Join(", ", result.Errors.Select(error => error.ErrorMessage));

        logger.LogWarning("AI tool '{ToolName}': {Operation} due to validation errors: {Errors}.", TheName, operation, errors);

        var guidance = await services.GetRequiredService<IContentItemPayloadAssistanceService>().GetGuidanceAsync(contentDefinition, cancellationToken);

        return
        $"""
        {operation} due to the following errors: {errors}.

        {ContentItemToolGuidance.EnsureNestedContentInstruction(guidance)}
        """;
    }
}
