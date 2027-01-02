using CrestApps.Core.Handlers;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Boards.Models;
using CrestApps.OrchardCore.Boards.Services;
using CrestApps.OrchardCore.Boards.Workflows;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Modules;
using OrchardCore.Workflows.Helpers;

namespace CrestApps.OrchardCore.Boards;

/// <summary>
/// The Boards workflow events (a board created, changed or deleted, a card moved) and the Move Board Card task.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddActivity<BoardCreatedEvent, BoardEventActivityDisplayDriver<BoardCreatedEvent>>();
        services.AddActivity<BoardUpdatedEvent, BoardEventActivityDisplayDriver<BoardUpdatedEvent>>();
        services.AddActivity<BoardDeletedEvent, BoardEventActivityDisplayDriver<BoardDeletedEvent>>();
        services.AddActivity<BoardCardMovedEvent, BoardEventActivityDisplayDriver<BoardCardMovedEvent>>();
        services.AddActivity<MoveBoardCardTask, MoveBoardCardTaskDisplayDriver>();
        services.TryAddScoped<BoardsWorkflowTrigger>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<Board>, BoardsWorkflowTrigger>(provider => provider.GetRequiredService<BoardsWorkflowTrigger>()));
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IBoardObserver, BoardsWorkflowTrigger>(provider => provider.GetRequiredService<BoardsWorkflowTrigger>()));
    }
}
