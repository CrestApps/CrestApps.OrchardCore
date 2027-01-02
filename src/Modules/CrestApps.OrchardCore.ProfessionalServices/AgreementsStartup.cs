using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.ProfessionalServices.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ProfessionalServices;

/// <summary>
/// The agreements step of the Get Started checklist, when Agreements is enabled.
/// </summary>
[RequireFeatures(AgreementsConstants.Features.Agreements)]
public sealed class AgreementsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IProfessionalServicesChecklistStep, AgreementsChecklistStep>());
    }
}
