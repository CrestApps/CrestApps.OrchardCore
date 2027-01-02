using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Resources.Services;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Resources;

/// <summary>
/// Makes content items a record kind, so modules can link to them.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Contents)]
public sealed class ContentsStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddRecordSource<ContentItemRecordSource>();
    }
}
