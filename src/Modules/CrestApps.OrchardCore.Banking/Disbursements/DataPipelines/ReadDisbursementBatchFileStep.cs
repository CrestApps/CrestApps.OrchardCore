using System.Security.Claims;
using CrestApps.OrchardCore.Banking.AchOrigination;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Banking.AchOrigination.Services;
using CrestApps.OrchardCore.Banking.DirectDeposit;
using CrestApps.OrchardCore.Banking.Disbursements.Models;
using CrestApps.OrchardCore.Banking.Disbursements.Services;
using CrestApps.OrchardCore.SourceAccess;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DataPipelines.Models;
using OrchardCore.DataPipelines.Steps;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Banking.Disbursements.DataPipelines;

/// <summary>
/// A data pipeline source of files: the bank files (Nacha) of released batches that wait to be sent, so Orchard's SFTP,
/// FTP or web API steps deliver them to the bank. The run's user (who published the pipeline) needs
/// <see cref="DisbursementsPermissions.ManageDisbursements"/>, and, since a bank file holds account numbers and is sent,
/// <see cref="AchOriginationPermissions.DownloadAchFiles"/> and <see cref="AchOriginationPermissions.TransmitAchFiles"/>,
/// and must be allowed to act on every disbursement of a batch for its file to be read. Each file is taken before it is
/// handed over, so a run that fails after the bank has it never sends it again: a person settles it. It is recorded as
/// sent only when a step of the run says that it delivered a file with its name to a server or a web API. Any other
/// destination, such as an e-mail or the media library, leaves it for a person to confirm.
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

    // The addresses of what takes a file for the bank: a server a file is uploaded to, or a web API.
    private static readonly string[] _destinations = ["sftp://", "ftps://", "ftp://", "https://", "http://"];

    /// <inheritdoc />
    public static string Name => StepName;

    /// <inheritdoc />
    public static LocalizationSource DisplayName { get; } = LocalizationSource.Create<ReadDisbursementBatchFileStep>("Read a disbursement batch file");

    /// <inheritdoc />
    public static LocalizationSource Description { get; } = LocalizationSource.Create<ReadDisbursementBatchFileStep>("Reads the bank files (ACH) of released disbursement batches that wait to be sent, to send them to the bank. Connect it straight to a step that uploads the files to the bank's server (SFTP or FTP) or sends them to its web API. A file that is saved, e-mailed, shared, zipped or renamed on the way is not recorded as sent: a person has to confirm that the bank has it. The address of that step must be the bank's own, final one: a file sent anywhere else counts as sent to the bank.");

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

        // A file is taken for good before it is handed over, so none is when nothing would get it.
        if (!output.IsConnected && !context.Run.IsPreview)
        {
            context.LogWarning("No bank file was read: no step after this one takes the files. Connect a step that sends them to the bank.");

            return;
        }

        var authorization = services.GetRequiredService<IAuthorizationService>();

        foreach (var permission in new[] { DisbursementsPermissions.ManageDisbursements, AchOriginationPermissions.TransmitAchFiles, AchOriginationPermissions.DownloadAchFiles })
        {
            if (!await authorization.AuthorizeAsync(context.Run.User, permission))
            {
                throw new InvalidOperationException($"The user who published the pipeline does not have the permission '{permission.Name}', so bank files are not read.");
            }
        }

        var files = services.GetRequiredService<IDisbursementFileStore>();
        var achFiles = services.GetRequiredService<IAchFileService>();
        var registrar = services.GetRequiredService<DisbursementBatchFileRegistrar>();
        var access = await services.GetRequiredService<ISourceAccessService>().GetFilterAsync(context.Run.User, SourceAccessLevel.Manage, context.CancellationToken);
        var since = context.GetState<DateTime?>(WatermarkKey) ?? DateTime.MinValue;
        var last = since;
        var isHeld = false;
        var taken = new List<(string BatchId, string FileId, string ClaimToken, string FileName)>();

        void Advance(DisbursementBatch batch)
        {
            // Later runs look again at a batch nobody settled, and at every batch after it.
            if (!isHeld && batch.ReleasedUtc is { } released && released > last)
            {
                last = released;
            }
        }

        foreach (var batch in await ListBatchesAsync(services.GetRequiredService<IDisbursementBatchManager>(), achFiles, since, context.CancellationToken))
        {
            context.CancellationToken.ThrowIfCancellationRequested();

            if (output.IsClosed)
            {
                break;
            }

            if (batch.Status == DisbursementBatchStatus.Canceled)
            {
                context.LogWarning($"The file of batch {batch.ItemId} was skipped: it was rejected or not sent.");
                Advance(batch);

                continue;
            }

            if (!batch.HasFile || !Allows(access, batch))
            {
                context.LogWarning($"The batch {batch.ItemId} was skipped: it has no file, or the publisher may not act on all its disbursements.");
                isHeld = true;

                continue;
            }

            var recorded = await achFiles.FindByGroupAsync(DisbursementsConstants.AchOwnerKind, batch.ItemId, context.CancellationToken);

            if (recorded is null && !DisbursementBatchFileRegistrar.CanRegister(batch))
            {
                context.LogWarning($"The file of batch {batch.ItemId} was skipped: it was sent or settled before bank files were recorded.");
                Advance(batch);

                continue;
            }

            var content = await files.ReadAsync(batch.ItemId, context.CancellationToken);

            // A batch released before files were recorded gets its record first, so it has a page where a person settles it.
            if (recorded is null && content is not null && !context.Run.IsPreview)
            {
                recorded = (await registrar.FindOrRegisterAsync(batch, context.CancellationToken)).File;
            }

            if (content is null || (recorded is null && !context.Run.IsPreview))
            {
                // The reason can name a payee and an amount, and the run's log is kept. Downloading the file says it to
                // someone who may see the batch.
                context.LogWarning(content is null
                    ? $"The file of batch {batch.ItemId} can't be read. The next run tries it again."
                    : $"The file of batch {batch.ItemId} could not be recorded. The next run tries it again.");
                isHeld = true;

                continue;
            }

            if (recorded is { Status: AchFileStatus.Transmitted or AchFileStatus.Acknowledged })
            {
                context.LogWarning($"The file of batch {batch.ItemId} was skipped: it was sent already.");
                Advance(batch);

                continue;
            }

            if (recorded is not null && await achFiles.CheckSendAsync(recorded, context.CancellationToken) is { } refusal)
            {
                context.LogWarning($"The file of batch {batch.ItemId} was skipped. {refusal}");

                // One that waits is read again whatever the last run read. One being sent is looked at again.
                if (recorded.Status == AchFileStatus.Created)
                {
                    Advance(batch);
                }
                else
                {
                    isHeld = true;
                }

                continue;
            }

            var file = context.Run.CreateFile(batch.FileName ?? $"batch-{batch.ItemId}.txt", "text/plain");

            await File.WriteAllBytesAsync(file.Path, content, context.CancellationToken);

            // Saved before the file is handed over. Whatever fails after this, no run sends it again by itself.
            if (!context.Run.IsPreview)
            {
                var claim = await achFiles.ClaimAsync(recorded.ItemId, context.Run.PipelineName, context.CancellationToken);

                if (!claim.Succeeded)
                {
                    context.LogWarning($"The file of batch {batch.ItemId} was skipped. {claim.Message}");
                    isHeld = true;

                    continue;
                }

                taken.Add((batch.ItemId, recorded.ItemId, claim.File.ClaimToken, file.FileName));
            }

            await output.WriteFileAsync(file, context.CancellationToken);
            Advance(batch);
        }

        // Saved only when the run succeeds.
        if (!context.Run.IsPreview && last > since)
        {
            context.SetState(WatermarkKey, (DateTime?)last);
        }

        if (context.Run.IsPreview || taken.Count == 0)
        {
            return;
        }

        // Once the run succeeds, each file a step sent to a server or a web API is recorded as sent, which stamps its batch,
        // and the delivery is recorded. A run can succeed without that, so the others stay being sent, for a person to settle.
        var run = context.Run;
        var pipeline = context.Run.PipelineName;
        var publisherId = context.Run.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;

        context.Run.OnSucceeded(async (scope, cancellationToken) =>
        {
            var manager = scope.GetRequiredService<IDisbursementBatchManager>();
            var recorder = scope.GetRequiredService<DisbursementFileRecorder>();
            var registry = scope.GetRequiredService<IAchFileService>();

            foreach (var (batchId, fileId, claimToken, fileName) in taken)
            {
                if (!IsDelivered(run, fileName, taken.Count(entry => entry.FileName == fileName)))
                {
                    scope.GetRequiredService<UnconfirmedAchFileNotifier>().ReportNotDelivered(fileId, fileName, pipeline, publisherId);

                    continue;
                }

                await MarkSentAsync(scope, registry, fileId, claimToken, pipeline, publisherId);

                if (await manager.FindByIdAsync(batchId, cancellationToken) is { } batch)
                {
                    await recorder.RecordAsync(batch, "delivered by a data pipeline", null, pipeline);
                }
            }
        });
    }

    // Every step that sends files records what it delivered, with the file's name. Two files with one name need two. A
    // delivery holds the id of its step and not the step's kind, so what counts is the address it names: only a step that
    // uploads to a server or calls a web API gives one. A file saved, e-mailed or shared may never reach the bank.
    private static bool IsDelivered(DataPipelineRunContext run, string fileName, int sameName)
        => run.Deliveries.Count(delivery => string.IsNullOrEmpty(delivery.Url)
            && delivery.Description is { } description
            && description.Contains(fileName, StringComparison.Ordinal)
            && _destinations.Any(destination => description.Contains(destination, StringComparison.OrdinalIgnoreCase))) >= sameName;

    // The batches released since the last run, and those whose recorded file still waits, however long ago they were
    // released: one that was let go out again, or that no run could send before.
    private static async Task<IReadOnlyList<DisbursementBatch>> ListBatchesAsync(IDisbursementBatchManager batches, IAchFileService achFiles, DateTime since, CancellationToken cancellationToken)
    {
        var found = (await batches.ListReleasedAsync(DisbursementsConstants.Providers.Nacha, since, cancellationToken)).ToList();
        var known = found.Select(batch => batch.ItemId).ToHashSet(StringComparer.Ordinal);

        foreach (var file in await achFiles.ListWaitingAsync(DisbursementsConstants.AchOwnerKind, cancellationToken))
        {
            if (!string.IsNullOrEmpty(file.GroupId) && known.Add(file.GroupId) && await batches.FindByIdAsync(file.GroupId, cancellationToken) is { ReleasedUtc: not null } batch)
            {
                found.Add(batch);
            }
        }

        return [.. found.OrderBy(batch => batch.ReleasedUtc)];
    }

    // The bank has the file now, so nothing cancels this. When the site can't record it, or somebody else said something
    // about the file meanwhile, a person is told.
    private static async Task MarkSentAsync(IServiceProvider services, IAchFileService registry, string fileId, string claimToken, string pipeline, string publisherId)
    {
        var notifier = services.GetRequiredService<UnconfirmedAchFileNotifier>();
        AchFileActionResult marked;

        try
        {
            marked = await registry.CompleteClaimAsync(fileId, claimToken, CancellationToken.None);
        }
        catch (Exception exception)
        {
            notifier.Report(fileId, null, pipeline, publisherId, null, exception);

            return;
        }

        if (!marked.Succeeded)
        {
            notifier.Report(fileId, marked.File?.FileName, pipeline, publisherId, marked.Message);
        }
    }

    private static bool Allows(SourceAccessFilter filter, DisbursementBatch batch)
        => Core.Services.DisbursementAccess.Allows(filter, batch);
}
