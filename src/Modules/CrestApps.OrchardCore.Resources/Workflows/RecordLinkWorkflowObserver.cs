using CrestApps.OrchardCore.Records;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Resources.Workflows;

/// <summary>
/// Starts the record link workflow events after the unit of work is saved. The correlation id is the link's id.
/// </summary>
internal sealed class RecordLinkWorkflowObserver : IRecordLinkObserver
{
    public Task LinkedAsync(RecordLink link, CancellationToken cancellationToken = default)
        => TriggerAsync(nameof(RecordLinkCreatedEvent), link);

    public Task UnlinkedAsync(RecordLink link, CancellationToken cancellationToken = default)
        => TriggerAsync(nameof(RecordLinkRemovedEvent), link);

    internal static Dictionary<string, object> Input(RecordLink link)
        => new()
        {
            ["LinkId"] = link.ItemId,
            ["From"] = link.From.ToString(),
            ["FromKind"] = link.From.Kind,
            ["FromId"] = link.From.Id,
            ["To"] = link.To.ToString(),
            ["ToKind"] = link.To.Kind,
            ["ToId"] = link.To.Id,
            ["Kind"] = link.Kind,
            ["CreatedById"] = link.CreatedById,
        };

    private static Task TriggerAsync(string name, RecordLink link)
    {
        var input = Input(link);

        ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<IWorkflowManager>().TriggerEventAsync(name, input, link.ItemId));

        return Task.CompletedTask;
    }
}
