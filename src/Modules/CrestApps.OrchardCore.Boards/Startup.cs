using CrestApps.Core.Handlers;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Boards.Core.Handlers;
using CrestApps.OrchardCore.Boards.Core.Indexes;
using CrestApps.OrchardCore.Boards.Drivers;
using CrestApps.OrchardCore.Boards.Migrations;
using CrestApps.OrchardCore.Boards.Models;
using CrestApps.OrchardCore.Boards.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.ResourceManagement;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Boards;

/// <summary>
/// Boards: their store, rules, pages, pins and permissions. The modules that own records add the board sources.
/// </summary>
public sealed class Startup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.Configure<StoreCollectionOptions>(options => options.Collections.Add(BoardsConstants.CollectionName));
        services.AddBoardsCore();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<Board>, BoardHandler>());
        services.AddPermissionProvider<BoardsPermissionsProvider>();
        services.AddIndexProvider<BoardIndexProvider>();
        services.AddDataMigration<BoardsMigrations>();
        services.AddDisplayDriver<Board, BoardDisplayDriver>();
        services.TryAddScoped<IBoardPins, UserBoardPins>();
        services.AddTransient<IConfigureOptions<ResourceManagementOptions>, BoardsResourceConfiguration>();
    }
}

/// <summary>
/// Provides the board permissions.
/// </summary>
internal sealed class BoardsPermissionsProvider : IPermissionProvider
{
    private readonly IEnumerable<Permission> _allPermissions =
    [
        BoardsPermissions.ManageBoards,
        BoardsPermissions.ManageOwnBoards,
    ];

    /// <inheritdoc/>
    public Task<IEnumerable<Permission>> GetPermissionsAsync()
        => Task.FromResult(_allPermissions);

    /// <inheritdoc/>
    public IEnumerable<PermissionStereotype> GetDefaultStereotypes()
        =>
        [
            new PermissionStereotype
            {
                Name = global::OrchardCore.OrchardCoreConstants.Roles.Administrator,
                Permissions = _allPermissions,
            },
        ];
}
