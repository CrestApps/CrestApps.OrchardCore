using CrestApps.Core;
using CrestApps.Core.AI.Clients;
using CrestApps.Core.AI.Completions;
using CrestApps.Core.AI.Deployments;
using CrestApps.Core.AI.Documents;
using CrestApps.Core.AI.Documents.Models;
using CrestApps.Core.AI.Documents.Services;
using CrestApps.Core.AI.Ingestion;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.AI.Resilience;
using CrestApps.Core.Infrastructure.Indexing;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.ApiKeys;
using CrestApps.OrchardCore.AI.Documents.Services;
using CrestApps.OrchardCore.Diagnostics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Indexing;

namespace CrestApps.OrchardCore.AI.Documents.Endpoints;

/// <summary>
/// An AI profile's knowledge documents over the API: list them, upload more, and remove one. Uploads are chunked,
/// embedded and indexed as they are from the profile's editor.
/// </summary>
internal static class AIProfileDocumentsApiEndpoints
{
    public static IEndpointRouteBuilder MapAIProfileDocumentsApi(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("api/ai/v1/profiles/{profileId}/documents")
            .RequireAuthorization(new AuthorizeAttribute { AuthenticationSchemes = AIApiKeys.ApiSchemes })
            .DisableAntiforgery()
            .WithTags("AI Knowledge");

        group.MapGet(string.Empty, ListAsync)
            .WithName("ListAIProfileDocuments")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Lists the documents an AI profile answers from.");

        group.MapPost(string.Empty, UploadAsync)
            .WithName("UploadAIProfileDocuments")
            .Accepts<IFormFileCollection>("multipart/form-data")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesValidationProblem()
            .WithSummary("Uploads documents for an AI profile to answer from, as multipart form files.");

        group.MapDelete("{documentId}", DeleteAsync)
            .WithName("DeleteAIProfileDocument")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Removes a document from an AI profile and from the index.");

        return routes;
    }

    private static async Task<Results<Ok<IReadOnlyList<ApiAIDocument>>, ProblemHttpResult>> ListAsync(
        string profileId,
        HttpContext httpContext,
        IAuthorizationService authorizationService,
        IAIProfileManager profileManager)
    {
        if (!await AIApiKeys.AuthorizeAsync(authorizationService, httpContext, AIApiKeys.Scopes.Knowledge, AIPermissions.ManageAIProfiles))
        {
            return Forbidden();
        }

        var profile = await profileManager.FindByIdAsync(profileId, httpContext.RequestAborted);

        if (profile is null)
        {
            return NotFound();
        }

        var documents = profile.TryGet<DocumentsMetadata>(out var metadata) ? metadata.Documents ?? [] : [];

        return TypedResults.Ok<IReadOnlyList<ApiAIDocument>>(documents.Select(ToApi).ToList());
    }

    private static async Task<Results<Ok<ApiAIDocumentUpload>, ValidationProblem, ProblemHttpResult>> UploadAsync(
        string profileId,
        HttpContext httpContext,
        IAuthorizationService authorizationService,
        IAIProfileManager profileManager,
        IAIDeploymentManager deploymentManager,
        IAIClientFactory clientFactory,
        IAIDocumentProcessingService processingService,
        IAIDocumentStore documentStore,
        IAIDocumentChunkStore chunkStore,
        IOptions<ChatDocumentsOptions> options,
        ILoggerFactory loggerFactory)
    {
        if (!await AIApiKeys.AuthorizeAsync(authorizationService, httpContext, AIApiKeys.Scopes.Knowledge, AIPermissions.ManageAIProfiles))
        {
            return Forbidden();
        }

        var profile = await profileManager.FindByIdAsync(profileId, httpContext.RequestAborted);

        if (profile is null)
        {
            return NotFound();
        }

        if (!httpContext.Request.HasFormContentType)
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["files"] = ["Send the files as multipart/form-data."] });
        }

        var form = await httpContext.Request.ReadFormAsync(httpContext.RequestAborted);

        if (form.Files.Count == 0)
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["files"] = ["Send at least one file."] });
        }

        return TypedResults.Ok(await ProfileDocumentChanges.UploadAsync(profile, form.Files, profileManager, deploymentManager,
            clientFactory, processingService, documentStore, chunkStore, options, loggerFactory, httpContext.RequestAborted));
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> DeleteAsync(
        string profileId,
        string documentId,
        HttpContext httpContext,
        IAuthorizationService authorizationService,
        IAIProfileManager profileManager,
        IAIDocumentStore documentStore,
        IAIDocumentChunkStore chunkStore)
    {
        if (!await AIApiKeys.AuthorizeAsync(authorizationService, httpContext, AIApiKeys.Scopes.Knowledge, AIPermissions.ManageAIProfiles))
        {
            return Forbidden();
        }

        var profile = await profileManager.FindByIdAsync(profileId, httpContext.RequestAborted);
        var metadata = profile is not null && profile.TryGet<DocumentsMetadata>(out var existing) ? existing : null;
        var info = metadata?.Documents?.FirstOrDefault(document => document.DocumentId == documentId);

        if (info is null)
        {
            return NotFound();
        }

        if (!await ProfileDocumentChanges.RemoveAsync(profile, metadata, info, profileManager, documentStore, chunkStore, httpContext.RequestAborted))
        {
            return NotFound();
        }

        return TypedResults.NoContent();
    }

    private static ApiAIDocument ToApi(ChatDocumentInfo document)
        => new(document.DocumentId, document.FileName, document.ContentType, document.FileSize);

    private static ProblemHttpResult Forbidden()
        => TypedResults.Problem(statusCode: StatusCodes.Status403Forbidden, title: "Forbidden");

    private static ProblemHttpResult NotFound()
        => TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, title: "Not found");
}

/// <summary>
/// A document an AI profile answers from.
/// </summary>
/// <param name="Id">The document.</param>
/// <param name="FileName">Its file name.</param>
/// <param name="ContentType">Its content type.</param>
/// <param name="Size">Its size in bytes.</param>
public sealed record ApiAIDocument(string Id, string FileName, string ContentType, long Size);

/// <summary>
/// What came of an upload.
/// </summary>
/// <param name="Added">The documents added.</param>
/// <param name="Errors">The files that were not, and why.</param>
public sealed record ApiAIDocumentUpload(IReadOnlyList<ApiAIDocument> Added, IReadOnlyList<string> Errors);
