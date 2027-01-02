using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Rates.Models;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Rates.Workflows;

/// <summary>
/// Starts <see cref="WorkRoleChangedEvent"/> after a work role is saved or removed.
/// </summary>
internal sealed class WorkRoleWorkflowHandler : CatalogEntryHandlerBase<WorkRole>
{
    public const string Created = "Created";
    public const string Updated = "Updated";
    public const string Deleted = "Deleted";

    public override Task CreatedAsync(CreatedContext<WorkRole> context, CancellationToken cancellationToken = default)
        => TriggerAsync(context.Model, Created);

    public override Task UpdatedAsync(UpdatedContext<WorkRole> context, CancellationToken cancellationToken = default)
        => TriggerAsync(context.Model, Updated);

    public override Task DeletedAsync(DeletedContext<WorkRole> context, CancellationToken cancellationToken = default)
        => TriggerAsync(context.Model, Deleted);

    private static Task TriggerAsync(WorkRole role, string change)
    {
        var input = new Dictionary<string, object>
        {
            ["WorkRoleId"] = role.ItemId,
            ["Code"] = role.Code,
            ["Name"] = role.Name,
            ["Active"] = role.Active,
            ["Change"] = change,
        };

        ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<IWorkflowManager>().TriggerEventAsync(nameof(WorkRoleChangedEvent), input, role.ItemId));

        return Task.CompletedTask;
    }
}
