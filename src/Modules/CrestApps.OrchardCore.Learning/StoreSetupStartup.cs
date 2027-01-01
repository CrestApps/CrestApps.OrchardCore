using CrestApps.OrchardCore.Commerce;
using CrestApps.OrchardCore.Learning.Commerce;
using CrestApps.OrchardCore.Learning.StoreSetup;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning;

/// <summary>
/// The steps about courses in Commerce's setup guide, for a site that sells them.
/// </summary>
[RequireFeatures(LearningCommerceConstants.Feature)]
public sealed class StoreSetupStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IStoreSetupStep, FirstCourseSetupStep>();
        services.AddScoped<IStoreSetupStep, TestEnrollmentSetupStep>();
    }
}
