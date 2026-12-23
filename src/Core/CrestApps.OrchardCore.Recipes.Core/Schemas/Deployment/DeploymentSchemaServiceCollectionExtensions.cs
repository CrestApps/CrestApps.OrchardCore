using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Provides extension methods for registering deployment step recipe schema definitions.
/// </summary>
public static class DeploymentSchemaServiceCollectionExtensions
{
    /// <summary>
    /// Registers a deployment step schema definition so the <c>deployment</c> recipe step can describe the
    /// step's <c>Step</c> payload.
    /// </summary>
    /// <typeparam name="TDefinition">The schema definition type.</typeparam>
    /// <param name="services">The service collection.</param>
    public static IServiceCollection AddDeploymentStepSchema<TDefinition>(this IServiceCollection services)
        where TDefinition : class, IDeploymentStepSchemaDefinition
    {
        ArgumentNullException.ThrowIfNull(services);

        return services.AddScoped<IDeploymentStepSchemaDefinition, TDefinition>();
    }

    /// <summary>
    /// Describes a deployment step that exports stored records or settings and has no other options than which records it
    /// exports.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="stepType">The deployment step's CLR type name.</param>
    /// <param name="displayText">The step's name, as the Add Step list shows it.</param>
    /// <param name="description">What the step exports, as a sentence.</param>
    /// <param name="selectionProperty">The member that lists the records to export when <c>IncludeAll</c> is false, or <see langword="null"/> for a step that exports everything.</param>
    public static IServiceCollection AddRecordsDeploymentStepSchema(this IServiceCollection services, string stepType, string displayText, string description, string selectionProperty = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        return services.AddScoped<IDeploymentStepSchemaDefinition>(_ => new RecordsDeploymentStepSchema(stepType, displayText, description, selectionProperty));
    }
}
