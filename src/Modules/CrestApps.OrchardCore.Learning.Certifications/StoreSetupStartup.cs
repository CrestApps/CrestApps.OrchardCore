using CrestApps.OrchardCore.Commerce;
using CrestApps.OrchardCore.Learning.Certifications.StoreSetup;
using CrestApps.OrchardCore.Learning.Commerce;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Certifications;

/// <summary>
/// The certificate step of Commerce's setup guide, for a site that sells courses.
/// </summary>
[RequireFeatures(LearningCommerceConstants.Feature)]
public sealed class StoreSetupStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
        => services.AddScoped<IStoreSetupStep, CourseCertificateSetupStep>();
}
