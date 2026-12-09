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
using CrestApps.OrchardCore.AI.Documents.Endpoints;
using CrestApps.OrchardCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Indexing;

namespace CrestApps.OrchardCore.AI.Documents.Services;

internal static class ProfileDocumentChanges
{
    internal static async Task<ApiAIDocumentUpload> UploadAsync(AIProfile profile, IEnumerable<IFormFile> files,
        IAIProfileManager profileManager, IAIDeploymentManager deploymentManager, IAIClientFactory clientFactory,
        IAIDocumentProcessingService processingService, IAIDocumentStore documentStore, IAIDocumentChunkStore chunkStore,
        IOptions<ChatDocumentsOptions> options, ILoggerFactory loggerFactory, CancellationToken token)
    {
        var metadata = profile.GetOrCreate<DocumentsMetadata>();
        metadata.Documents ??= [];

        var chatDeployment = await deploymentManager.ResolveSlotAsync(AIDeploymentSlotNames.Chat, deploymentName: profile.ChatDeploymentName, cancellationToken: token);
        var embeddingDeployment = await deploymentManager.ResolveSlotAsync(AIDeploymentSlotNames.Embedding, clientName: chatDeployment?.ClientName, cancellationToken: token);
        var embeddingGenerator = embeddingDeployment is null
            ? null
            : await clientFactory.CreateEmbeddingGeneratorAsync(embeddingDeployment, builder => builder.UseDefaultResilience().UseUsageLabels(purpose: AIUsagePurposes.Indexing));

        var logger = loggerFactory.CreateLogger(typeof(ProfileDocumentChanges));
        var added = new List<ApiAIDocument>();
        var errors = new List<string>();
        var processed = new List<AIDocument>();

        foreach (var file in files)
        {
            if (file is null || file.Length == 0)
            {
                continue;
            }

            var extension = Path.GetExtension(file.FileName);

            if (!options.Value.EmbeddableFileExtensions.Contains(extension))
            {
                errors.Add($"{file.FileName}: the file type '{extension}' is not supported for profile documents.");

                continue;
            }

            try
            {
                var result = await processingService.ProcessFileAsync(
                    file,
                    profile.ItemId,
                    AIConstants.DocumentReferenceTypes.Profile,
                    embeddingGenerator,
                    metadata.MaxIndexableCharacters,
                    metadata.DescribeFiguresInUploads);

                if (!result.Success)
                {
                    errors.Add($"{file.FileName}: {result.Error}");

                    continue;
                }

                await documentStore.CreateAsync(result.Document, cancellationToken: token);

                foreach (var chunk in result.Chunks)
                {
                    await chunkStore.CreateAsync(chunk, cancellationToken: token);
                }

                metadata.Documents.Add(result.DocumentInfo);
                processed.Add(result.Document);
                var info = result.DocumentInfo;
                added.Add(new ApiAIDocument(info.DocumentId, info.FileName, info.ContentType, info.FileSize));
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Could not process the uploaded document for profile '{ProfileId}'.", profile.ItemId);
                errors.Add($"{file.FileName}: it could not be processed.");
            }
        }

        if (processed.Count > 0)
        {
            profile.Put(metadata);
            await profileManager.UpdateAsync(profile, cancellationToken: token);
            ProfileDocumentChunkIndexer.ScheduleIndexing(processed);
        }

        return new ApiAIDocumentUpload(added, errors);
    }

    internal static async Task<bool> RemoveAsync(AIProfile profile, DocumentsMetadata metadata, ChatDocumentInfo info,
        IAIProfileManager profileManager, IAIDocumentStore documentStore, IAIDocumentChunkStore chunkStore, CancellationToken token)
    {
        var documentId = info.DocumentId;
        var chunkIds = new List<string>();

        if (await documentStore.FindByIdAsync(documentId, cancellationToken: token) is { } document)
        {
            if (document.ReferenceType != AIConstants.DocumentReferenceTypes.Profile || document.ReferenceId != profile.ItemId)
            {
                return false;
            }

            chunkIds.AddRange((await chunkStore.GetChunksByAIDocumentIdAsync(document.ItemId)).Select(chunk => chunk.ItemId));
            await chunkStore.DeleteByDocumentIdAsync(document.ItemId);
            await documentStore.DeleteAsync(document, cancellationToken: token);
        }

        metadata.Documents.Remove(info);
        profile.Put(metadata);
        await profileManager.UpdateAsync(profile, cancellationToken: token);

        if (chunkIds.Count > 0)
        {
            DeferredWork.Add("ai_document_chunk_removal", scope => RemoveChunksAsync(scope, chunkIds));
        }

        return true;
    }

    private static async Task RemoveChunksAsync(ShellScope scope, List<string> chunkIds)
    {
        var services = scope.ServiceProvider;
        var indexProfiles = await services.GetRequiredService<IIndexProfileStore>().GetByTypeAsync(AIConstants.AIDocumentsIndexingTaskType);

        foreach (var indexProfile in indexProfiles)
        {
            if (services.GetKeyedService<IDocumentIndexManager>(indexProfile.ProviderName) is { } indexManager)
            {
                await indexManager.DeleteDocumentsAsync(indexProfile, chunkIds);
            }
        }
    }
}
