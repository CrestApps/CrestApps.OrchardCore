using System.Globalization;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Banking.AchOrigination.Services;
using CrestApps.OrchardCore.Banking.Disbursements.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Workflows;

/// <summary>
/// Starts the ACH Origination workflow events after the change is saved.
/// </summary>
internal sealed class AchOriginationWorkflowObserver : IAchOriginationObserver
{
    public Task OnFileChangedAsync(AchFileChange change, CancellationToken cancellationToken = default)
    {
        if (change.Kind == AchFileChangeKind.Transmitted)
        {
            Trigger(nameof(AchFileTransmittedEvent), Input(change), change.File.ItemId);
        }

        return Task.CompletedTask;
    }

    public Task OnReturnItemChangedAsync(AchReturnItemChange change, CancellationToken cancellationToken = default)
    {
        // Received once: what a person does about it later starts nothing.
        if (change.IsNew)
        {
            Trigger(change.Item.Kind == AchReturnItemKind.NoticeOfChange ? nameof(AchNocReceivedEvent) : nameof(AchReturnReceivedEvent), Input(change), change.Item.OwnerId);
        }

        return Task.CompletedTask;
    }

    internal static Dictionary<string, object> Input(AchFileChange change)
    {
        var file = change.File;

        return new Dictionary<string, object>
        {
            ["FileId"] = file.ItemId,
            ["FileName"] = file.FileName,
            ["OriginatorId"] = file.ProfileId,
            ["OriginatorName"] = file.ProfileName,
            ["OwnerKind"] = file.OwnerKind,
            ["GroupId"] = file.GroupId,
            ["SourceKind"] = file.SourceKind,
            ["EntryCount"] = file.EntryCount,
            ["TotalCredits"] = AccountCheckAmounts.Visible(file.SourceKind, file.TotalCredits),
            ["TotalDebits"] = AccountCheckAmounts.Visible(file.SourceKind, file.TotalDebits),
            ["Reference"] = file.TransportReference,
            ["Actor"] = change.Actor,
        };
    }

    // Never the corrected data of a notice, which can be an account number.
    internal static Dictionary<string, object> Input(AchReturnItemChange change)
    {
        var item = change.Item;

        return new Dictionary<string, object>
        {
            ["ReturnId"] = item.ItemId,
            ["Kind"] = item.Kind.ToString(),
            ["Status"] = item.Status.ToString(),
            ["Code"] = item.Code,
            ["Action"] = item.Action,
            ["TraceNumber"] = item.TraceNumber,
            ["Name"] = item.Name,
            ["Amount"] = AccountCheckAmounts.Visible(item.SourceKind, item.Amount),
            ["IsDebit"] = item.IsDebit,
            ["OwnerKind"] = item.OwnerKind,
            ["OwnerId"] = item.OwnerId,
            ["SourceKind"] = item.SourceKind,
            ["FileId"] = item.FileId,
            ["DueDate"] = item.DueDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["Note"] = item.Note,
            ["Actor"] = change.Actor,
        };
    }

    private static void Trigger(string name, Dictionary<string, object> input, string correlationId)
        => ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<IWorkflowManager>().TriggerEventAsync(name, input, correlationId));
}
