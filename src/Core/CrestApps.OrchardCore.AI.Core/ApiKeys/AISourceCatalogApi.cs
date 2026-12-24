using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.AI.Models;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Core.Recipes;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.Core.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Core.ApiKeys;

/// <summary>
/// Maps list, get, create, update and delete endpoints for records kept by source, such as data sources, file sources
/// and web crawlers, in the shape their recipe steps take.
/// </summary>
/// <remarks>
/// A record is never returned with its secrets, not even protected ones; an update that leaves them out keeps them, unless
/// it moves the record to another server.
/// </remarks>
public static class AISourceCatalogApi
{
    private static readonly HashSet<string> _settingObjects = new(StringComparer.OrdinalIgnoreCase)
    {
        nameof(ExtensibleEntity.Properties),
        "Settings",
    };

    /// <summary>
    /// Maps the endpoints under <c>api/ai/v1/{path}</c>.
    /// </summary>
    /// <typeparam name="T">The record type.</typeparam>
    /// <param name="routes">The route builder.</param>
    /// <param name="path">The path, such as <c>data-sources</c>.</param>
    /// <param name="entityName">The record's name in operation ids, such as <c>AIDataSource</c>.</param>
    /// <param name="displayName">The record's name in summaries, such as <c>data source</c>.</param>
    /// <param name="permission">The permission to manage the records.</param>
    /// <returns>The route builder.</returns>
    public static IEndpointRouteBuilder MapAISourceCatalogApi<T>(this IEndpointRouteBuilder routes, string path, string entityName, string displayName, Permission permission)
        where T : CatalogItem, ISourceAwareModel
    {
        var group = routes.MapGroup($"api/ai/v1/{path}")
            .RequireAuthorization(new AuthorizeAttribute { AuthenticationSchemes = AIApiKeys.ApiSchemes })
            .DisableAntiforgery()
            .WithTags("AI Knowledge");

        group.MapGet(string.Empty, (string source, HttpContext httpContext, IAuthorizationService authorizationService, ISourceCatalogManager<T> manager) =>
            ListAsync(source, permission, httpContext, authorizationService, manager))
            .WithName($"List{entityName}s")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .WithSummary($"Lists every {displayName}, optionally of one source.");

        group.MapGet("{id}", (string id, HttpContext httpContext, IAuthorizationService authorizationService, ISourceCatalogManager<T> manager) =>
            GetAsync(id, permission, httpContext, authorizationService, manager))
            .WithName($"Get{entityName}")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary($"Gets a {displayName}.");

        group.MapPost(string.Empty, (JsonObject body, HttpContext httpContext, IAuthorizationService authorizationService, ISourceCatalogManager<T> manager, [FromServices] AIDataSourceConnectionPicker connectionPicker = null) =>
            CreateAsync(body, path, displayName, permission, httpContext, authorizationService, manager, connectionPicker))
            .WithName($"Create{entityName}")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesValidationProblem()
            .WithSummary($"Creates a {displayName} from the JSON its recipe step takes, with its Source.");

        group.MapPut("{id}", (string id, JsonObject body, HttpContext httpContext, IAuthorizationService authorizationService, ISourceCatalogManager<T> manager, [FromServices] AIDataSourceConnectionPicker connectionPicker = null) =>
            UpdateAsync(id, body, permission, httpContext, authorizationService, manager, connectionPicker))
            .WithName($"Update{entityName}")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesValidationProblem()
            .WithSummary($"Updates a {displayName} with the given settings, leaving the rest as they are. Its credentials must be sent again to move it to another server.");

        group.MapDelete("{id}", async Task<Results<NoContent, ProblemHttpResult>> (string id, HttpContext httpContext, IAuthorizationService authorizationService, ISourceCatalogManager<T> manager) =>
        {
            if (!await AIApiKeys.AuthorizeAsync(authorizationService, httpContext, AIApiKeys.Scopes.Knowledge, permission))
            {
                return Forbidden();
            }

            var item = await manager.FindByIdAsync(id, httpContext.RequestAborted);

            if (item is null)
            {
                return NotFound();
            }

            await manager.DeleteAsync(item, httpContext.RequestAborted);

            return TypedResults.NoContent();
        })
            .WithName($"Delete{entityName}")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary($"Deletes a {displayName}.");

        return routes;
    }

    internal static async Task<Results<Ok<IReadOnlyList<T>>, ProblemHttpResult>> ListAsync<T>(
        string source,
        Permission permission,
        HttpContext httpContext,
        IAuthorizationService authorizationService,
        ISourceCatalogManager<T> manager)
        where T : CatalogItem, ISourceAwareModel
    {
        if (!await AIApiKeys.AuthorizeAsync(authorizationService, httpContext, AIApiKeys.Scopes.Knowledge, permission))
        {
            return Forbidden();
        }

        var items = string.IsNullOrWhiteSpace(source)
            ? await manager.GetAllAsync(httpContext.RequestAborted)
            : await manager.GetAsync(source, httpContext.RequestAborted);

        return TypedResults.Ok<IReadOnlyList<T>>(items.Select(item => WithoutSecrets(item)).ToList());
    }

    internal static async Task<Results<Ok<T>, ProblemHttpResult>> GetAsync<T>(
        string id,
        Permission permission,
        HttpContext httpContext,
        IAuthorizationService authorizationService,
        ISourceCatalogManager<T> manager)
        where T : CatalogItem, ISourceAwareModel
    {
        if (!await AIApiKeys.AuthorizeAsync(authorizationService, httpContext, AIApiKeys.Scopes.Knowledge, permission))
        {
            return Forbidden();
        }

        var item = await manager.FindByIdAsync(id, httpContext.RequestAborted);

        return item is null ? NotFound() : TypedResults.Ok(WithoutSecrets(item));
    }

    internal static async Task<Results<Created<T>, ValidationProblem, ProblemHttpResult>> CreateAsync<T>(
        JsonObject body,
        string path,
        string displayName,
        Permission permission,
        HttpContext httpContext,
        IAuthorizationService authorizationService,
        ISourceCatalogManager<T> manager,
        AIDataSourceConnectionPicker connectionPicker = null)
        where T : CatalogItem, ISourceAwareModel
    {
        if (!await AIApiKeys.AuthorizeAsync(authorizationService, httpContext, AIApiKeys.Scopes.Knowledge, permission))
        {
            return Forbidden();
        }

        if (body is not null && RefuseUnclear(body) is { } unclear)
        {
            return unclear;
        }

        var source = body?["Source"]?.GetValue<string>();

        if (string.IsNullOrWhiteSpace(source))
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["source"] = [$"Name the {displayName}'s source."] });
        }

        if (RefuseProtectedSecrets(body) is { } problem)
        {
            return problem;
        }

        body.Remove(nameof(CatalogItem.ItemId));
        var item = await manager.NewAsync(source, body, httpContext.RequestAborted);
        var stored = AsStored(item);

        if (stored.ReferencesOtherSecretsThan(null) && !await MayChooseSecretsAsync(authorizationService, httpContext))
        {
            return SecretForbidden();
        }

        if (!await MayBindConnectionAsync(null, stored, connectionPicker))
        {
            return ConnectionForbidden();
        }

        var validation = await manager.ValidateAsync(stored, httpContext.RequestAborted);

        if (!validation.Succeeded)
        {
            return Invalid(validation);
        }

        await manager.CreateAsync(item, httpContext.RequestAborted);

        return TypedResults.Created($"/api/ai/v1/{path}/{item.ItemId}", WithoutSecrets(item));
    }

    internal static async Task<Results<Ok<T>, ValidationProblem, ProblemHttpResult>> UpdateAsync<T>(
        string id,
        JsonObject body,
        Permission permission,
        HttpContext httpContext,
        IAuthorizationService authorizationService,
        ISourceCatalogManager<T> manager,
        AIDataSourceConnectionPicker connectionPicker = null)
        where T : CatalogItem, ISourceAwareModel
    {
        if (!await AIApiKeys.AuthorizeAsync(authorizationService, httpContext, AIApiKeys.Scopes.Knowledge, permission))
        {
            return Forbidden();
        }

        var item = await manager.FindByIdAsync(id, httpContext.RequestAborted);

        if (item is null)
        {
            return NotFound();
        }

        body ??= [];

        if (RefuseUnclear(body) is { } unclear)
        {
            return unclear;
        }

        body.Remove(nameof(CatalogItem.ItemId));
        body.Remove("Source");

        if (RefuseProtectedSecrets(body) is { } problem)
        {
            return problem;
        }

        // Validate a copy first: the manager saves as it updates.
        var current = JsonSerializer.SerializeToNode(item) as JsonObject ?? [];
        var stored = current[nameof(ExtensibleEntity.Properties)]?.DeepClone() as JsonObject;

        // What the caller gives, under the names the record uses, to tell it from what the merge keeps.
        var given = Merge(new JsonObject { [nameof(ExtensibleEntity.Properties)] = new JsonObject() }, body)[nameof(ExtensibleEntity.Properties)] as JsonObject;

        Merge(current, body);

        var changed = current[nameof(ExtensibleEntity.Properties)] as JsonObject;
        IngestionSourceCredentials.ReplaceSecretNames(changed, given);

        var movedSecrets = IngestionSourceCredentials.GetMovedSecrets(stored, changed);

        // A caller of the API never sees a stored secret, so whoever moves the record may not know it.
        if (movedSecrets.Count > 0)
        {
            return TypedResults.ValidationProblem(movedSecrets.ToDictionary(
                secret => $"{nameof(ExtensibleEntity.Properties)}.{secret}",
                _ => new[] { IngestionSourceCredentials.MovedMessage }));
        }

        KeepUnsentProperties(body, changed);

        var copy = await manager.NewAsync(item.Source, current, httpContext.RequestAborted);
        copy.ItemId = item.ItemId;
        copy = AsStored(copy);

        // A record that moves to another server sends its secrets there, so keeping one is choosing it again.
        var known = IngestionSourceCredentials.Moves(stored, changed) ? null : AsStored(item);

        if (copy.ReferencesOtherSecretsThan(known) && !await MayChooseSecretsAsync(authorizationService, httpContext))
        {
            return SecretForbidden();
        }

        if (!await MayBindConnectionAsync(AsStored(item), copy, connectionPicker))
        {
            return ConnectionForbidden();
        }

        var validation = await manager.ValidateAsync(copy, httpContext.RequestAborted);

        if (!validation.Succeeded)
        {
            return Invalid(validation);
        }

        await manager.UpdateAsync(item, body, httpContext.RequestAborted);

        return TypedResults.Ok(WithoutSecrets(item));
    }

    /// <summary>
    /// Refuses JSON that the save would read in another way than the checks made before it: <c>Properties</c> or
    /// <c>Settings</c> that is not an object, which the save skips and the checks would take for empty, and a name given
    /// twice, in different casing or not, of which each could read another one.
    /// </summary>
    /// <param name="body">The JSON a caller sent.</param>
    /// <returns>The problem, or <see langword="null"/> when the JSON is clear.</returns>
    public static ValidationProblem RefuseUnclear(JsonObject body)
    {
        ArgumentNullException.ThrowIfNull(body);

        // Before anything reads the body: reading an object that gives a name twice throws.
        if (RepeatedJsonNames.Find(body) is { } repeated)
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]> { [repeated] = ["This name is given more than once in the same object. Send it once."] });
        }

        foreach (var (name, value) in body)
        {
            if (value is not JsonObject && _settingObjects.Contains(name))
            {
                return TypedResults.ValidationProblem(new Dictionary<string, string[]> { [name] = ["Send an object with the settings to change, or leave it out to keep them all."] });
            }
        }

        return null;
    }

    private static ValidationProblem RefuseProtectedSecrets(JsonObject body)
    {
        var refused = IngestionSourceSecrets.RemoveProtected(body);

        return refused.Count == 0
            ? null
            : TypedResults.ValidationProblem(refused.Distinct(StringComparer.Ordinal).ToDictionary(
                secret => secret,
                _ => new[] { IngestionSourceCredentials.ProtectedMessage }));
    }

    // Not every record's handler merges the extension data it is given: a data source replaces its own. The caller was never
    // shown the secrets, so what is saved is the merged data that was checked, with the secrets and settings not sent.
    private static void KeepUnsentProperties(JsonObject body, JsonObject changed)
    {
        var names = body
            .Where(property => string.Equals(property.Key, nameof(ExtensibleEntity.Properties), StringComparison.OrdinalIgnoreCase))
            .Select(property => property.Key)
            .ToArray();

        if (names.Length == 0 || changed is null)
        {
            return;
        }

        foreach (var name in names)
        {
            body.Remove(name);
        }

        body[nameof(ExtensibleEntity.Properties)] = changed.DeepClone();
    }

    // A copy, so the secrets stay on the record that is stored.
    private static T WithoutSecrets<T>(T item)
        where T : CatalogItem
    {
        var options = ExtensibleEntityExtensions.JsonSerializerOptions;
        var node = JsonSerializer.SerializeToNode(item, options);

        IngestionSourceSecrets.Remove(node[nameof(ExtensibleEntity.Properties)]);

        return node.Deserialize<T>(options);
    }

    /// <summary>
    /// Merges changes into a JSON object, object by object. Names are matched ignoring case, as the record's JSON is read
    /// when it is saved: a change sent as <c>properties</c> changes the record's <c>Properties</c>, so the copy that is
    /// checked holds what is saved.
    /// </summary>
    /// <param name="target">The object changed.</param>
    /// <param name="changes">The changes.</param>
    /// <returns>The target.</returns>
    public static JsonObject Merge(JsonObject target, JsonObject changes)
    {
        ArgumentNullException.ThrowIfNull(target);

        foreach (var (key, value) in changes ?? [])
        {
            var targetKey = FindKey(target, key);

            if (value is JsonObject child && target[targetKey] is JsonObject existing)
            {
                Merge(existing, child);

                continue;
            }

            // An object can give a name twice too, in different casing, so it is merged into an empty one.
            target[targetKey] = value is JsonObject added ? Merge([], added) : value?.DeepClone();
        }

        return target;
    }

    /// <summary>
    /// Gets a copy of a record as it reads once it is saved and read back: through the same JSON converters, which build
    /// its <c>Properties</c> and <c>Settings</c> ignoring the case of their names. A change sent as
    /// <c>aiAgentAccessMetadata</c> may sit beside the typed name in memory, where a check reading the typed name misses
    /// it, yet apply once the record is read back; a check run on this copy sees it.
    /// </summary>
    /// <typeparam name="T">The type of the record.</typeparam>
    /// <param name="item">The record.</param>
    /// <returns>The copy, or <see langword="null"/>.</returns>
    public static T AsStored<T>(T item)
        where T : class
    {
        if (item is null)
        {
            return null;
        }

        var options = ExtensibleEntityExtensions.JsonSerializerOptions;

        return JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(item, options), options);
    }

    // The target's own name for a key, matched ignoring case, or the key itself when the target has none.
    private static string FindKey(JsonObject target, string key)
    {
        if (target.ContainsKey(key))
        {
            return key;
        }

        foreach (var (existingKey, _) in target)
        {
            if (string.Equals(existingKey, key, StringComparison.OrdinalIgnoreCase))
            {
                return existingKey;
            }
        }

        return key;
    }

    /// <summary>
    /// Turns a validation result into a validation problem.
    /// </summary>
    /// <param name="validation">The result.</param>
    /// <returns>The problem.</returns>
    public static ValidationProblem Invalid(ValidationResultDetails validation)
    {
        ArgumentNullException.ThrowIfNull(validation);

        return TypedResults.ValidationProblem(validation.Errors
            .GroupBy(error => error.MemberNames?.FirstOrDefault() ?? string.Empty)
            .ToDictionary(group => group.Key, group => group.Select(error => error.ErrorMessage).ToArray()));
    }

    // A data source that uses a data connection reads with the connection's credentials, so binding one, or changing which
    // one, takes the permission the editors' picker asks for; keeping the stored one does not (review 8, G6).
    private static async Task<bool> MayBindConnectionAsync<T>(T stored, T candidate, AIDataSourceConnectionPicker connectionPicker)
    {
        if (candidate is not AIDataSource dataSource || AIDataSourceConnectionPicker.GetConnectionId(dataSource) is not { } connectionId)
        {
            return true;
        }

        if (stored is AIDataSource storedDataSource &&
            string.Equals(AIDataSourceConnectionPicker.GetConnectionId(storedDataSource), connectionId, StringComparison.Ordinal))
        {
            return true;
        }

        return connectionPicker is not null && await connectionPicker.CanPickAsync();
    }

    // Without this check, whoever may manage these records could send any secret of the site to an address of their own.
    private static Task<bool> MayChooseSecretsAsync(IAuthorizationService authorizationService, HttpContext httpContext)
        => AIApiKeys.AuthorizeAsync(authorizationService, httpContext, AIApiKeys.Scopes.Knowledge, SecretPermissions.ViewSecrets);

    private static ProblemHttpResult SecretForbidden()
        => TypedResults.Problem(statusCode: StatusCodes.Status403Forbidden, title: "Forbidden", detail: "Naming a secret, or moving a record that uses one to another server, takes the 'View secrets' permission.");

    private static ProblemHttpResult ConnectionForbidden()
        => TypedResults.Problem(statusCode: StatusCodes.Status403Forbidden, title: "Forbidden", detail: "Binding a data source to a data connection takes the permission to manage data connections.");

    private static ProblemHttpResult Forbidden()
        => TypedResults.Problem(statusCode: StatusCodes.Status403Forbidden, title: "Forbidden");

    private static ProblemHttpResult NotFound()
        => TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, title: "Not found");
}
