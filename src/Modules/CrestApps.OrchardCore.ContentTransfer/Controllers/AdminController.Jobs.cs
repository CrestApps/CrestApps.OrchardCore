using CrestApps.OrchardCore.Calendars;
using System.Data;
using System.Diagnostics;
using System.Security.Claims;
using CrestApps.OrchardCore.ContentTransfer.Filters;
using CrestApps.OrchardCore.ContentTransfer.Indexes;
using CrestApps.OrchardCore.ContentTransfer.Models;
using CrestApps.OrchardCore.ContentTransfer.Services;
using CrestApps.OrchardCore.ContentTransfer.Telemetry;
using CrestApps.OrchardCore.ContentTransfer.ViewModels;
using CrestApps.OrchardCore.Diagnostics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore;
using OrchardCore.Admin;
using OrchardCore.BackgroundJobs;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Display;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.ContentManagement.Records;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Entities;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.FileStorage;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Routing;
using YesSql;
using YesSql.Filters.Query;
using YesSql.Services;
using StatusCodes = Microsoft.AspNetCore.Http.StatusCodes;

namespace CrestApps.OrchardCore.ContentTransfer.Controllers;

// The background jobs an entry starts once the request that queued it has ended: import, export and deletion.
public sealed partial class AdminController
{
    private static void TriggerImportProcessing(string entryId)
    {
        var traceParent = TraceContextPropagation.Capture();

        ContentTransferDiagnostics.Add(ContentTransferDiagnostics.JobsTriggered, 1, ContentTransferDiagnostics.JobTag, "import");

        ShellScope.AddDeferredTask(async scope =>
        {
            await HttpBackgroundJob.ExecuteAfterEndOfRequestAsync(
                $"content-transfer-import-{entryId}",
                entryId,
                traceParent,
                static (backgroundScope, id, parent) => RunJobAsync(
                    backgroundScope,
                    "contenttransfer_import",
                    parent,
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
                static (backgroundScope, id, parent) => RunJobAsync(
                    backgroundScope,
                    "contenttransfer_export",
                    parent,
                    jobScope => BackgroundTasks.ExportFilesBackgroundTask.ProcessEntriesAsync(jobScope.ServiceProvider, id, CancellationToken.None)));
        });
    }

    private static void TriggerEntryDeletion(string entryId)
    {
        var traceParent = TraceContextPropagation.Capture();

        ContentTransferDiagnostics.Add(ContentTransferDiagnostics.JobsTriggered, 1, ContentTransferDiagnostics.JobTag, "delete");

        ShellScope.AddDeferredTask(async scope =>
        {
            await HttpBackgroundJob.ExecuteAfterEndOfRequestAsync(
                $"content-transfer-delete-{entryId}",
                entryId,
                traceParent,
                static (backgroundScope, id, parent) => RunJobAsync(
                    backgroundScope,
                    "contenttransfer_delete",
                    parent,
                    async jobScope =>
                    {
                        var manager = jobScope.ServiceProvider.GetRequiredService<IContentTransferEntryManager>();
                        await manager.DeleteAsync(id);
                    }));
        });
    }

    /// <summary>
    /// Runs a job queued after the request, measured as deferred work linked to the request that queued it.
    /// </summary>
    private static Task RunJobAsync(
        ShellScope scope,
        string name,
        string traceParent,
        Func<ShellScope, Task> work)
        => DeferredWork.RunAsync(name, traceParent, scope, work);
}
