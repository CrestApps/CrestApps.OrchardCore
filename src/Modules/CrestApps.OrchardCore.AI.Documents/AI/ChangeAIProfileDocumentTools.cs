using System.Security.Claims;
using System.Text.Json;
using CrestApps.Core;
using CrestApps.Core.AI.Clients;
using CrestApps.Core.AI.Deployments;
using CrestApps.Core.AI.Documents;
using CrestApps.Core.AI.Documents.Models;
using CrestApps.Core.AI.Documents.Services;
using CrestApps.Core.AI.Ingestion;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Orchestration;
using CrestApps.Core.AI.Profiles;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Documents.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.FileStorage;
using OrchardCore.Media;

namespace CrestApps.OrchardCore.AI.Documents.AI;

internal sealed class RemoveAIProfileDocumentTool : AIFunction
{
    public const string TheName = "removeAIProfileDocument";

    public override string Name => TheName;

    public override string Description => "Removes one profile document and its chunks. Get the profile and document ids from listAIProfileDocuments.";

    public override JsonElement JsonSchema { get; } = JsonSerializer.Deserialize<JsonElement>("""
        {"type":"object","properties":{"profileId":{"type":"string"},"documentId":{"type":"string"}},"required":["profileId","documentId"],"additionalProperties":false}
        """);

    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        var services = arguments.Services;
        if (!await AIModuleTools.IsAuthorizedAsync(services, AIPermissions.ManageAIProfiles))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        var manager = services.GetRequiredService<IAIProfileManager>();
        var id = AIModuleTools.ReadString(arguments, "profileId");
        var documentId = AIModuleTools.ReadString(arguments, "documentId");
        if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(documentId) ||
            await manager.FindByIdAsync(id, cancellationToken) is not { } profile ||
            !profile.TryGet<DocumentsMetadata>(out var metadata) ||
            metadata.Documents?.FirstOrDefault(d => d.DocumentId == documentId) is not { } info ||
            !await ProfileDocumentChanges.RemoveAsync(profile, metadata, info, manager,
                services.GetRequiredService<IAIDocumentStore>(), services.GetRequiredService<IAIDocumentChunkStore>(), cancellationToken))
        {
            return "Choose a document belonging to this profile with listAIProfileDocuments.";
        }

        return AIModuleTools.Json(new { profileId = id, documentId, removed = true });
    }
}

internal sealed class AddAIProfileDocumentTool : AIFunction
{
    public const string TheName = "addAIProfileDocument";

    public override string Name => TheName;

    public override string Description => "Shares one media file or copies an indexed document from the caller’s current chat into a profile. People using that profile can retrieve its contents. Supply exactly one source.";

    public override JsonElement JsonSchema { get; } = JsonSerializer.Deserialize<JsonElement>("""
        {"type":"object","properties":{"profileId":{"type":"string"},"mediaPath":{"type":"string"},"chatDocumentId":{"type":"string"}},"required":["profileId"],"additionalProperties":false}
        """);

    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        var services = arguments.Services;
        if (!await AIModuleTools.IsAuthorizedAsync(services, AIPermissions.ManageAIProfiles))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        var id = AIModuleTools.ReadString(arguments, "profileId");
        var path = AIModuleTools.ReadString(arguments, "mediaPath");
        var chatId = AIModuleTools.ReadString(arguments, "chatDocumentId");
        if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(path) == string.IsNullOrWhiteSpace(chatId))
        {
            return "Give a profile id and either a media path or a current chat document id.";
        }

        var manager = services.GetRequiredService<IAIProfileManager>();
        if (await manager.FindByIdAsync(id, cancellationToken) is not { } profile)
        {
            return "Choose an existing profile.";
        }

        if (!string.IsNullOrWhiteSpace(chatId))
        {
            var userId = AIModuleTools.GetCaller(services)?.FindFirstValue(ClaimTypes.NameIdentifier);
            var invocation = AIInvocationScope.Current;
            var resource = invocation?.ToolExecutionContext?.Resource;
            AIChatSession session = null;
            if (invocation?.Items.TryGetValue(nameof(AIChatSession), out var value) == true)
            {
                session = value as AIChatSession;
            }

            var source = await services.GetRequiredService<IAIDocumentStore>().FindByIdAsync(chatId, cancellationToken);
            if (!BelongsToCaller(source, userId, resource, session))
            {
                return "Choose a document attached to your current chat.";
            }

            var metadata = profile.GetOrCreate<DocumentsMetadata>();
            metadata.Documents ??= [];
            var copy = await services.GetRequiredService<ProfileTemplateDocumentCloner>().CopyAsync(profile, source, metadata);
            profile.Put(metadata);
            await manager.UpdateAsync(profile, cancellationToken: cancellationToken);
            ProfileDocumentChunkIndexer.ScheduleIndexing([copy]);
            return AIModuleTools.Json(new { profileId = id, documentId = copy.ItemId, copy.FileName });
        }

        var store = services.GetService<IMediaFileStore>();
        if (store == null || path.Any(char.IsControl) || path.IndexOfAny([':', '%', (char)92]) >= 0 ||
            path.Split('/').Any(s => string.IsNullOrWhiteSpace(s) || s.EndsWith('.') || s.EndsWith(' ')) ||
            store.NormalizePath(path) != path ||
            !await AIModuleTools.IsAuthorizedAsync(services, MediaPermissions.ManageMedia) ||
            !await AIModuleTools.IsAuthorizedAsync(services, MediaPermissions.ManageMediaFolder, path) ||
            await store.GetFileInfoAsync(path) is not { IsDirectory: false, Length: > 0 } file)
        {
            return "Choose a nonempty media file you can manage.";
        }

        await using var stream = await store.GetFileStreamAsync(path);
        var upload = new FormFile(stream, 0, file.Length, "files", Path.GetFileName(path)) { Headers = new HeaderDictionary() };
        var types = new Microsoft.AspNetCore.StaticFiles.FileExtensionContentTypeProvider();
        upload.ContentType = types.TryGetContentType(path, out var contentType) ? contentType : "application/octet-stream";
        var result = await ProfileDocumentChanges.UploadAsync(profile, [upload], manager,
            services.GetRequiredService<IAIDeploymentManager>(), services.GetRequiredService<IAIClientFactory>(),
            services.GetRequiredService<IAIDocumentProcessingService>(), services.GetRequiredService<IAIDocumentStore>(),
            services.GetRequiredService<IAIDocumentChunkStore>(), services.GetRequiredService<IOptions<ChatDocumentsOptions>>(),
            services.GetRequiredService<ILoggerFactory>(), cancellationToken);
        return result.Added.Count == 1
            ? AIModuleTools.Json(new { profileId = id, documentId = result.Added[0].Id, result.Added[0].FileName })
            : "The file could not be added. Check its format and the profile’s document settings.";
    }

    internal static bool BelongsToCaller(AIDocument source, string userId, object resource, AIChatSession session)
    {
        if (source == null || string.IsNullOrWhiteSpace(source.ReferenceId) || string.IsNullOrWhiteSpace(userId))
        {
            return false;
        }

        return resource switch
        {
            ChatInteraction interaction => interaction.OwnerId == userId &&
                source.ReferenceType == AIConstants.DocumentReferenceTypes.ChatInteraction && source.ReferenceId == interaction.ItemId,
            AIProfile => session?.UserId == userId &&
                source.ReferenceType == AIConstants.DocumentReferenceTypes.ChatSession && source.ReferenceId == session.SessionId,
            _ => false,
        };
    }
}
