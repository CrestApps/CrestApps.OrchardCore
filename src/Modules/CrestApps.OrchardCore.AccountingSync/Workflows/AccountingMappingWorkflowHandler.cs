using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.AccountingSync.Models;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.AccountingSync.Workflows;

internal sealed class AccountingMappingWorkflowHandler : CatalogEntryHandlerBase<AccountingMapping>
{
    public override Task CreatedAsync(CreatedContext<AccountingMapping> context, CancellationToken cancellationToken = default)
        => TriggerAsync(context.Model, "Created");

    public override Task UpdatedAsync(UpdatedContext<AccountingMapping> context, CancellationToken cancellationToken = default)
        => TriggerAsync(context.Model, "Updated");

    public override Task DeletedAsync(DeletedContext<AccountingMapping> context, CancellationToken cancellationToken = default)
        => TriggerAsync(context.Model, "Deleted");

    private static Task TriggerAsync(AccountingMapping mapping, string change)
    {
        var input = new Dictionary<string, object>
        {
            ["MappingId"] = mapping.ItemId,
            ["Provider"] = mapping.ProviderName,
            ["Kind"] = mapping.Kind,
            ["LocalId"] = mapping.LocalId,
            ["ExternalId"] = mapping.ExternalId,
            ["Change"] = change,
        };

        if (ShellScope.Current is not null)
        {
            ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<IWorkflowManager>().TriggerEventAsync(nameof(AccountingMappingChangedEvent), input, mapping.ItemId));
        }

        return Task.CompletedTask;
    }
}
