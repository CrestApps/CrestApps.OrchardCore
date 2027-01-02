using CrestApps.OrchardCore.PublicForms;
using CrestApps.OrchardCore.Resources.PublicForms;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Resources;

/// <summary>
/// Makes Orchard Core's ReCaptcha the challenge of every public form (<see cref="IPublicFormChallenge"/>), once its
/// keys are set.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.ReCaptcha)]
public sealed class ReCaptchaStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IPublicFormChallenge, ReCaptchaPublicFormChallenge>());
    }
}
