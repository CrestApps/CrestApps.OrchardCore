using System.Security.Claims;
using CrestApps.OrchardCore.ContentTransfer.Models;
using CrestApps.OrchardCore.ContentTransfer.Telemetry;
using CrestApps.OrchardCore.ContentTransfer.ViewModels;
using CrestApps.OrchardCore.Diagnostics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore;
using OrchardCore.BackgroundJobs;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.Entities;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.FileStorage;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.ContentTransfer.Services;

internal static class ContentTransferQueue
{
    internal static ContentTransferEntry NewExport(ClaimsPrincipal user, string type, string extension, DateTime now)
        => new()
        {
            EntryId = IdGenerator.GenerateId(),
            ContentType = type,
            Owner = user.FindFirstValue(ClaimTypes.NameIdentifier),
            Author = user.Identity.Name,
            UploadedFileName = $"{type}_Export{extension}",
            StoredFileName = $"{type}_Export_{Guid.NewGuid():N}{extension}",
            Status = ContentTransferEntryStatus.New,
            Direction = ContentTransferDirection.Export,
            CreatedUtc = now,
        };

    internal static async Task<ContentTransferEntry> ImportAsync(IServiceProvider services, ClaimsPrincipal user,
        ContentTypeDefinition definition, ImportContent content, string fileName, Stream stream, CancellationToken token)
    {
        if (definition != null)
        {
            var types = await GetRowContentTypesAsync(services, user, definition);
            content.Alter<ImportContentOptionsPart>(options => options.RowContentTypes = types);
        }

        var store = services.GetRequiredService<IContentTransferFileStore>();
        var stored = await store.CreateFileFromStreamAsync(Guid.NewGuid() + Path.GetExtension(fileName), stream, false);
        var entry = new ContentTransferEntry
        {
            EntryId = IdGenerator.GenerateId(),
            ContentType = content.ContentTypeName,
            Owner = user.FindFirstValue(ClaimTypes.NameIdentifier),
            Author = user.Identity.Name,
            UploadedFileName = fileName,
            StoredFileName = stored,
            Status = ContentTransferEntryStatus.Pending,
            Direction = ContentTransferDirection.Import,
            CreatedUtc = services.GetRequiredService<IClock>().UtcNow,
        };

        content.CopyPropertiesTo(entry);
        await EnqueueAsync(services.GetRequiredService<ISession>(), entry, token);
        return entry;
    }

    internal static async Task EnqueueAsync(ISession session, ContentTransferEntry entry, CancellationToken token)
    {
        ContentTransferDiagnostics.SetTraceParent(entry);
        await session.SaveAsync(entry, false, collection: null, cancellationToken: token);
        await session.SaveChangesAsync(token);

        if (entry.Direction == ContentTransferDirection.Import)
        {
            TriggerImportProcessing(entry.EntryId);
        }
        else
        {
            TriggerExportProcessing(entry.EntryId);
        }
    }

    private static async Task<string[]> GetRowContentTypesAsync(IServiceProvider services, ClaimsPrincipal user, ContentTypeDefinition contentTypeDefinition)
    {
        var candidates = ContentImportRowTypes.Collect(services.GetServices<IContentImportRowTypeProvider>(), contentTypeDefinition);

        if (candidates.Count < 2)
        {
            return [];
        }

        var allowed = new List<string> { contentTypeDefinition.Name };

        foreach (var type in candidates.Skip(1))
        {
            var definition = await services.GetRequiredService<IContentDefinitionManager>().GetTypeDefinitionAsync(type);

            if (definition is not null &&
                definition.GetSettings<ContentTypeTransferSettings>().AllowBulkImport &&
                await services.GetRequiredService<IAuthorizationService>().AuthorizeAsync(user, ContentTransferPermissions.ImportContentFromFile, (object)type))
            {
                allowed.Add(type);
            }
        }

        return allowed.Count < 2 ? [] : [.. allowed];
    }

    internal static void TriggerImportProcessing(string entryId)
    {
        var traceParent = TraceContextPropagation.Capture();

        ContentTransferDiagnostics.Add(ContentTransferDiagnostics.JobsTriggered, 1, ContentTransferDiagnostics.JobTag, "import");

        ShellScope.AddDeferredTask(async scope =>
        {
            await HttpBackgroundJob.ExecuteAfterEndOfRequestAsync(
                $"content-transfer-import-{entryId}",
                entryId,
                traceParent,
                static (backgroundScope, id, parent) => DeferredWork.RunAsync(
                    "contenttransfer_import", parent, backgroundScope,
                    jobScope => BackgroundTasks.ImportFilesBackgroundTask.ProcessEntriesAsync(jobScope.ServiceProvider, id, CancellationToken.None)));
        });
    }

    private static void TriggerExportProcessing(string entryId)
    {
        var traceParent = TraceContextPropagation.Capture();

        ContentTransferDiagnostics.Add(ContentTransferDiagnostics.JobsTriggered, 1, ContentTransferDiagnostics.JobTag, "export");

        ShellScope.AddDeferredTask(async scope =>
        {
            await HttpBackgroundJob.ExecuteAfterEndOfRequestAsync(
                $"content-transfer-export-{entryId}",
                entryId,
                traceParent,
                static (backgroundScope, id, parent) => DeferredWork.RunAsync(
                    "contenttransfer_export", parent, backgroundScope,
                    jobScope => BackgroundTasks.ExportFilesBackgroundTask.ProcessEntriesAsync(jobScope.ServiceProvider, id, CancellationToken.None)));
        });
    }
}
