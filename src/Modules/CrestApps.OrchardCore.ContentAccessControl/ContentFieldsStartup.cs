using CrestApps.OrchardCore.ContentAccessControl.ContentFields;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DisplayManagement.Implementation;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ContentAccessControl;

/// <summary>
/// Leaves out of a displayed content picker field the items the reader may not open.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.ContentFields)]
public sealed class ContentFieldsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IShapeDisplayEvents, RestrictedContentPickerShapeEvents>();
    }
}
