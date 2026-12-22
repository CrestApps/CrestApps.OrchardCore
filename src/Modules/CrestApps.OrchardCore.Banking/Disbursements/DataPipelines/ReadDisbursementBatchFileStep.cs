using System.Security.Claims;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Banking.AchOrigination.Services;
using CrestApps.OrchardCore.Banking.Disbursements.Models;
using CrestApps.OrchardCore.Banking.Disbursements.Services;
using CrestApps.OrchardCore.SourceAccess;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DataPipelines.Models;
using OrchardCore.DataPipelines.Steps;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Banking.Disbursements.DataPipelines;

/// <summary>
/// A data pipeline source of files: the bank files (Nacha) of the batches released since the last successful run, so
/// Orchard's SFTP, FTP, web API or e-mail steps deliver them to the bank. The run's user (who published the pipeline)
/// needs <see cref="DisbursementsPermissions.ManageDisbursements"/>, since a bank file holds account numbers, and must
/// be allowed to act on every disbursement of a batch for its file to be read. Each file is taken before it is handed
/// over, so a run that fails after the bank has it never sends it again: a person settles it.
/// </summary>
public sealed class ReadDisbursementBatchFileStep : DataPipelineStepType<ReadDisbursementBatchFileStep>, IDataPipelineStepType
{
    /// <summary>
    /// The step type's name.
    /// </summary>
    public const string StepName = "ReadDisbursementBatchFile";

    /// <summary>
    /// The state key of the release time of the last batch read.
    /// </summary>
    public const string WatermarkKey = "lastReleasedUtc";

    /// <inheritdoc />
    public static string Name => StepName;

    /// <inheritdoc />
    public static LocalizationSource DisplayName { get; } = LocalizationSource.Create<ReadDisbursementBatchFileStep>("Read a disbursement batch file");

    /// <inheritdoc />
    public static LocalizationSource Description { get; } = LocalizationSource.Create<ReadDisbursementBatchFileStep>("Reads the bank files (ACH) of the disbursement batches released since the last successful run, to send to the bank.");

    /// <inheritdoc />
    public static DataPipelineStepCategory Category => DataPipelineStepCategory.Source;

    /// <inheritdoc />
    public override IReadOnlyList<DataPipelinePort> GetOutputs(DataPipelineStep step)
        => [new DataPipelinePort(DataPipelinePort.Output, "Files", DataPipelinePortKind.Files)];

    /// <inheritdoc />
    public override async Task ExecuteAsync(DataPipelineStepContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var output = context.GetOutput(DataPipelinePort.Output);
        var services = context.Services;

        if (!await services.GetRequiredService<IAuthorizationService>().AuthorizeAsync(context.Run.User, DisbursementsPermissions.ManageDisbursements))
        {
            throw new InvalidOperationException("The user who published the pipeline may not manage disbursements, so bank files are not read.");
        }

        var batches = services.GetRequiredService<IDisbursementBatchManager>();
        var files = services.GetRequiredService<IDisbursementFileStore>();
        var achFiles = services.GetRequiredService<IAchFileService>();
        var disbursements = services.GetRequiredService<IDisbursementService>();
        var access = await services.GetRequiredService<ISourceAccessService>().GetFilterAsync(context.Run.User, SourceAccessLevel.Manage, context.CancellationToken);
        var since = context.GetState<DateTime?>(WatermarkKey) ?? DateTime.MinValue;
        var last = since;
        var isHeld = false;
        var delivered = new List<(string BatchId, string FileId)>();

        void Advance(DisbursementBatch batch)
        {
            // Later runs look again at a batch whose file nobody settled, and at every batch after it.
            if (!isHeld && batch.ReleasedUtc is { } released && released > last)
            {
                last = released;
            }
        }

        foreach (var batch in await batches.ListReleasedAsync(DisbursementsConstants.Providers.Nacha, since, context.CancellationToken))
        {
            context.CancellationToken.ThrowIfCancellationRequested();

            if (output.IsClosed)
            {
                break;
            }

            if (!batch.HasFile || !Allows(access, batch))
            {
                context.LogWarning($"The batch {batch.ItemId} was skipped: it has no file, or the publisher may not act on all its disbursements.");

                continue;
            }

            var recorded = await achFiles.FindByGroupAsync(DisbursementsConstants.AchOwnerKind, batch.ItemId, context.CancellationToken);

            if (recorded is { Status: AchFileStatus.Transmitting })
            {
                context.LogWarning($"The file of batch {batch.ItemId} was skipped: it was being sent when something failed. Check with the bank whether it arrived, then settle it under ACH files.");
                isHeld = true;

                continue;
            }

            // A person sent it, or the bank refused it, which cancels the batch. One made before files were recorded was
            // taken by an earlier run.
            if (batch.Status == DisbursementBatchStatus.Canceled
                || recorded is { Status: not AchFileStatus.Created }
                || (recorded is null && (batch.DeliveredUtc is not null || batch.DeliveryStartedUtc is not null)))
            {
                context.LogWarning($"The file of batch {batch.ItemId} was skipped: it was sent or rejected already, or an earlier run took it.");
                Advance(batch);

                continue;
            }

            var content = await files.ReadAsync(batch.ItemId, context.CancellationToken);

            if (content is null)
            {
                context.LogWarning($"The file of batch {batch.ItemId} can't be read.");

                continue;
            }

            var file = context.Run.CreateFile(batch.FileName ?? $"batch-{batch.ItemId}.txt", "text/plain");

            await File.WriteAllBytesAsync(file.Path, content, context.CancellationToken);

            // Saved before the file is handed over. Whatever fails after this, no run sends it again by itself.
            if (!context.Run.IsPreview)
            {
                var claimed = recorded is null
                    ? await disbursements.ClaimFileAsync(batch.ItemId, context.Run.PipelineName, context.CancellationToken)
                    : (await achFiles.ClaimAsync(recorded.ItemId, context.Run.PipelineName, context.CancellationToken)).Succeeded;

                if (!claimed)
                {
                    context.LogWarning($"The file of batch {batch.ItemId} was skipped: someone else is sending or changing it.");
                    isHeld = true;

                    continue;
                }
            }

            delivered.Add((batch.ItemId, recorded?.ItemId));
            await output.WriteFileAsync(file, context.CancellationToken);
            Advance(batch);
        }

        // Saved only when the run succeeds.
        if (!context.Run.IsPreview && last > since)
        {
            context.SetState(WatermarkKey, (DateTime?)last);
        }

        if (context.Run.IsPreview || delivered.Count == 0)
        {
            return;
        }

        // Once the run succeeds, each batch shows when and by which pipeline its file went out, and it is recorded.
        var pipeline = context.Run.PipelineName;
        var publisherId = context.Run.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;

        context.Run.OnSucceeded(async (scope, cancellationToken) =>
        {
            var manager = scope.GetRequiredService<IDisbursementBatchManager>();
            var recorder = scope.GetRequiredService<DisbursementFileRecorder>();
            var registry = scope.GetRequiredService<IAchFileService>();
            var now = scope.GetRequiredService<IClock>().UtcNow;

            foreach (var (batchId, fileId) in delivered)
            {
                if (fileId is not null)
                {
                    await MarkSentAsync(scope, registry, fileId, pipeline, publisherId, cancellationToken);

                    if (await manager.FindByIdAsync(batchId, cancellationToken) is { } recorded)
                    {
                        await recorder.RecordAsync(recorded, "delivered by a data pipeline", null, pipeline);
                    }

                    continue;
                }

                // The recorded file stamps the batch too; a batch made before files were recorded is stamped here.
                if (await manager.FindByIdAsync(batchId, cancellationToken) is { } stamped)
                {
                    stamped.DeliveredUtc = now;
                    stamped.DeliveredBy = pipeline;
                    await manager.UpdateAsync(stamped, cancellationToken: cancellationToken);
                    await recorder.RecordAsync(stamped, "delivered by a data pipeline", null, pipeline);
                }
            }
        });
    }

    // The bank has the file now. When the site can't record that, a person is told: the file waits as being sent, and no
    // run takes it again.
    private static async Task MarkSentAsync(IServiceProvider services, IAchFileService registry, string fileId, string pipeline, string publisherId, CancellationToken cancellationToken)
    {
        var notifier = services.GetRequiredService<UnconfirmedAchFileNotifier>();
        AchFileActionResult marked;

        try
        {
            marked = await registry.MarkTransmittedAsync(fileId, pipeline, cancellationToken);
        }
        catch (Exception exception)
        {
            notifier.Report(fileId, null, pipeline, publisherId, null, exception);

            return;
        }

        // Someone who marked it sent meanwhile said the same.
        if (!marked.Succeeded && marked.File is not { Status: AchFileStatus.Transmitted or AchFileStatus.Acknowledged })
        {
            notifier.Report(fileId, marked.File?.FileName, pipeline, publisherId, marked.Message);
        }
    }

    private static bool Allows(SourceAccessFilter filter, DisbursementBatch batch)
        => Core.Services.DisbursementAccess.Allows(filter, batch);
}
