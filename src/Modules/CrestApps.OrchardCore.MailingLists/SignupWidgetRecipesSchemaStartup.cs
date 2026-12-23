using CrestApps.OrchardCore.MailingLists.Recipes;
using CrestApps.OrchardCore.Recipes.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.MailingLists;

/// <summary>
/// Describes the sign-up form part to CrestApps Recipes.
/// </summary>
[Feature(MailingListsConstants.Features.SignupWidget)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class SignupWidgetRecipesSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IContentSchemaDefinition, MailingListSignupPartSchemaDefinition>();
    }
}
