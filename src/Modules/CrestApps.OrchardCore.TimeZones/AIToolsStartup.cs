using CrestApps.Core.AI;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Records;
using CrestApps.OrchardCore.TimeZones.AI;
using CrestApps.OrchardCore.TimeZones.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.TimeZones;

/// <summary>
/// Registers the time zone map AI tool and the writable <c>timeZoneMap</c> kind of the generic record tools
/// (<c>listRecords</c>, <c>getRecord</c>, <c>saveRecord</c>, <c>deleteRecord</c>) whenever the Time Zones and AI features
/// are on. Both need <c>ManageTimeZoneMaps</c>, as the Time Zones admin pages do. A save replays the map's editor (name
/// on create only, and the time zone) and the catalog handler's checks (a valid time zone, one map per time zone).
/// </summary>
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIToolsStartup : StartupBase
{
    /// <summary>
    /// The name of the record kind of the time zone maps.
    /// </summary>
    public const string TimeZoneMapKind = "timeZoneMap";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIToolsStartup(IStringLocalizer<AIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<ListTimeZoneMapsTool>(ListTimeZoneMapsTool.TheName)
            .WithTitle(S["List Time Zone Maps"])
            .WithDescription(S["Lists the friendly time zone names shown in time zone pickers and the time zone each maps to, with an optional name filter."])
            .WithCategory(S["Time Zones"])
            .Selectable();

        services.AddAIRecordKind<TimeZoneMap>(TimeZoneMapKind, kind => kind
            .WithTitle(S["Time zone map"])
            .WithDescription(S["a friendly time zone name shown in time zone pickers, such as \"Mountain Time (Denver)\", and the IANA time zone it maps to, such as America/Denver; one map per time zone; the name is set when the map is created and can't be changed after"])
            .WithPermission(TimeZonesConstants.Permissions.ManageTimeZoneMaps)
            .UseCatalogManager<INamedCatalogManager<TimeZoneMap>>()
            .WithProjection(map => new
            {
                id = map.ItemId,
                name = map.Name,
                timeZoneId = map.TimeZoneId,
            })
            .UseEditorReplay());
    }
}
