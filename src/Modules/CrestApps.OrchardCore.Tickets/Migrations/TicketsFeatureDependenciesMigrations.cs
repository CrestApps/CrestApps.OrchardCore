using CrestApps.OrchardCore.Boards;
using CrestApps.OrchardCore.Core.Migrations;
using OrchardCore.Data.Migration;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.Tickets.Migrations;

/// <summary>
/// Enables the features Tickets came to depend on on a site that had Tickets on before: Boards, which now keeps the ticket
/// boards.
/// </summary>
internal sealed class TicketsFeatureDependenciesMigrations : DataMigration
{
    internal static readonly string[] FeatureIds =
    [
        BoardsConstants.Features.Boards,
    ];

    private readonly ShellSettings _shellSettings;
    private readonly IShellFeaturesManager _shellFeaturesManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="TicketsFeatureDependenciesMigrations"/> class.
    /// </summary>
    /// <param name="shellSettings">The tenant's settings.</param>
    /// <param name="shellFeaturesManager">The features manager.</param>
    public TicketsFeatureDependenciesMigrations(ShellSettings shellSettings, IShellFeaturesManager shellFeaturesManager)
    {
        _shellSettings = shellSettings;
        _shellFeaturesManager = shellFeaturesManager;
    }

    /// <summary>
    /// Enables the features.
    /// </summary>
    /// <returns>The version.</returns>
    public async Task<int> CreateAsync()
        => await NewFeatureDependencies.EnableAsync(_shellSettings, _shellFeaturesManager, "enable-tickets-dependencies", FeatureIds) ? 1 : 0;
}
