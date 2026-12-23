using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.AI.Models;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Core.Recipes;
using CrestApps.OrchardCore.Core.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Core.ApiKeys;

/// <summary>
/// Maps list, get, create, update and delete endpoints for records kept by source, such as data sources, file sources
/// and web crawlers, in the shape their recipe steps take.
/// </summary>
public static class AISourceCatalogApi
{
    private static readonly JsonNodeOptions _caseInsensitive = new() { PropertyNameCaseInsensitive = true };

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

        group.MapGet(string.Empty, async Task<Results<Ok<IReadOnlyList<T>>, ProblemHttpResult>> (string source, HttpContext httpContext, IAuthorizationService authorizationService, ISourceCatalogManager<T> manager) =>
        {
            if (!await AIApiKeys.AuthorizeAsync(authorizationService, httpContext, AIApiKeys.Scopes.Knowledge, permission))
            {
                return Forbidden();
            }

            var items = string.IsNullOrWhiteSpace(source)
                ? await manager.GetAllAsync(httpContext.RequestAborted)
                : await manager.GetAsync(source, httpContext.RequestAborted);

            return TypedResults.Ok<IReadOnlyList<T>>(items.ToList());
        })
            .WithName($"List{entityName}s")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .WithSummary($"Lists every {displayName}, optionally of one source.");

        group.MapGet("{id}", async Task<Results<Ok<T>, ProblemHttpResult>> (string id, HttpContext httpContext, IAuthorizationService authorizationService, ISourceCatalogManager<T> manager) =>
        {
            if (!await AIApiKeys.AuthorizeAsync(authorizationService, httpContext, AIApiKeys.Scopes.Knowledge, permission))
            {
                return Forbidden();
            }

            var item = await manager.FindByIdAsync(id, httpContext.RequestAborted);

            return item is null ? NotFound() : TypedResults.Ok(item);
        })
            .WithName($"Get{entityName}")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary($"Gets a {displayName}.");

        group.MapPost(string.Empty, async Task<Results<Created<T>, ValidationProblem, ProblemHttpResult>> (JsonObject body, HttpContext httpContext, IAuthorizationService authorizationService, ISourceCatalogManager<T> manager) =>
        {
            if (!await AIApiKeys.AuthorizeAsync(authorizationService, httpContext, AIApiKeys.Scopes.Knowledge, permission))
            {
                return Forbidden();
            }

            var source = body?["Source"]?.GetValue<string>();

            if (string.IsNullOrWhiteSpace(source))
            {
                return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["source"] = [$"Name the {displayName}'s source."] });
            }

            body.Remove(nameof(CatalogItem.ItemId));
            var item = await manager.NewAsync(source, body, httpContext.RequestAborted);

            if (item.ReferencesOtherSecretsThan(null) && !await MayChooseSecretsAsync(authorizationService, httpContext))
            {
                return SecretForbidden();
            }

            var validation = await manager.ValidateAsync(item, httpContext.RequestAborted);

            if (!validation.Succeeded)
            {
                return Invalid(validation);
            }

            await manager.CreateAsync(item, httpContext.RequestAborted);

            return TypedResults.Created($"/api/ai/v1/{path}/{item.ItemId}", item);
        })
            .WithName($"Create{entityName}")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesValidationProblem()
            .WithSummary($"Creates a {displayName} from the JSON its recipe step takes, with its Source.");

        group.MapPut("{id}", async Task<Results<Ok<T>, ValidationProblem, ProblemHttpResult>> (string id, JsonObject body, HttpContext httpContext, IAuthorizationService authorizationService, ISourceCatalogManager<T> manager) =>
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
            body.Remove(nameof(CatalogItem.ItemId));
            body.Remove("Source");

            // Validate a copy first: the manager saves as it updates. The body is bound without regard to letter case, and the
            // save reads it that way, so the copy is built the same way: otherwise a lowercase "properties" would sit next to
            // "Properties" in the copy, unseen by the check below, and still be saved.
            var kept = WithoutCredentialsOfAnotherServer(item, body, httpContext.RequestServices);
            var current = JsonNode.Parse(JsonSerializer.SerializeToUtf8Bytes(kept), _caseInsensitive) as JsonObject ?? new JsonObject(_caseInsensitive);
            var copy = await manager.NewAsync(item.Source, Merge(current, body), httpContext.RequestAborted);
            copy.ItemId = item.ItemId;

            // Naming the secret the record already uses is choosing it anew once the record points at another server.
            if (copy.ReferencesOtherSecretsThan(kept) && !await MayChooseSecretsAsync(authorizationService, httpContext))
            {
                return SecretForbidden();
            }

            var validation = await manager.ValidateAsync(copy, httpContext.RequestAborted);

            if (!validation.Succeeded)
            {
                return Invalid(validation);
            }

            var removed = RemoveCredentialsOfAnotherServer(item, body, httpContext.RequestServices);
            await manager.UpdateAsync(item, body, httpContext.RequestAborted);

            if (item is IngestionSource ingestionSource)
            {
                var logger = httpContext.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(AISourceCatalogApi));

                IngestionSourceCredentials.LogRemoved(logger, ingestionSource, removed);
            }

            return TypedResults.Ok(item);
        })
            .WithName($"Update{entityName}")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesValidationProblem()
            .WithSummary($"Updates a {displayName} with the given settings, leaving the rest as they are.");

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

    /// <summary>
    /// Merges changes into a JSON object, object by object.
    /// </summary>
    /// <param name="target">The object changed.</param>
    /// <param name="changes">The changes.</param>
    /// <returns>The target.</returns>
    public static JsonObject Merge(JsonObject target, JsonObject changes)
    {
        ArgumentNullException.ThrowIfNull(target);

        foreach (var (key, value) in changes ?? [])
        {
            if (value is JsonObject child && target[key] is JsonObject existing)
            {
                Merge(existing, child);

                continue;
            }

            target[key] = value?.DeepClone();
        }

        return target;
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

    // A copy, so a refused update leaves the record as it is.
    private static T WithoutCredentialsOfAnotherServer<T>(T item, JsonObject body, IServiceProvider services)
        where T : CatalogItem
    {
        if (item is not IngestionSource)
        {
            return item;
        }

        var copy = JsonSerializer.Deserialize<T>(JsonSerializer.SerializeToUtf8Bytes(item));

        RemoveCredentialsOfAnotherServer(copy, body, services);

        return copy;
    }

    private static IReadOnlyCollection<string> RemoveCredentialsOfAnotherServer<T>(T item, JsonObject body, IServiceProvider services)
        where T : CatalogItem
        => item is IngestionSource source
            ? IngestionSourceCredentials.RemoveOfAnotherServer(source, body, services.GetRequiredService<IOptions<IngestionSourceSecretOptions>>().Value)
            : [];

    // Without this check, whoever may manage these records could send any secret of the site to an address of their own.
    private static Task<bool> MayChooseSecretsAsync(IAuthorizationService authorizationService, HttpContext httpContext)
        => AIApiKeys.AuthorizeAsync(authorizationService, httpContext, AIApiKeys.Scopes.Knowledge, SecretPermissions.ViewSecrets);

    private static ProblemHttpResult SecretForbidden()
        => TypedResults.Problem(statusCode: StatusCodes.Status403Forbidden, title: "Forbidden", detail: "Naming a secret takes the 'View secrets' permission.");

    private static ProblemHttpResult Forbidden()
        => TypedResults.Problem(statusCode: StatusCodes.Status403Forbidden, title: "Forbidden");

    private static ProblemHttpResult NotFound()
        => TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, title: "Not found");
}
