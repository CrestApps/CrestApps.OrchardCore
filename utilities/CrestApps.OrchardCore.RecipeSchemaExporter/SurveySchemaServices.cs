using CrestApps.OrchardCore.Surveys.Controls;
using CrestApps.OrchardCore.Surveys.Core;
using CrestApps.OrchardCore.Surveys.Core.Schemas;
using CrestApps.OrchardCore.Surveys.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;

namespace CrestApps.OrchardCore.RecipeSchemaExporter;

/// <summary>
/// Provides the services the Surveys recipe step schemas need: the survey definition schema builder, with the
/// settings of every built-in question type, as the Surveys feature registers them.
/// </summary>
internal static class SurveySchemaServices
{
    /// <summary>
    /// Registers the survey definition schema builder.
    /// </summary>
    /// <param name="services">The exporter's services.</param>
    public static void Register(IServiceCollection services)
    {
        services.AddSingleton(CreateDefinitionSchemaBuilder());
    }

    // The registry lists a type only when its handler resolves, which needs a tenant; the schema only needs the
    // descriptors, so the built-in types are registered on their own and listed as the registry orders them.
    private static SurveyDefinitionSchemaBuilder CreateDefinitionSchemaBuilder()
    {
        var controlServices = new ServiceCollection()
            .AddSurveysControls()
            .AddSurveysFileUploadControl();

        using var provider = controlServices.BuildServiceProvider();

        var controls = provider.GetRequiredService<IOptions<SurveyControlOptions>>().Value.Controls.Values
            .OrderBy(descriptor => descriptor.Category, StringComparer.Ordinal)
            .ThenBy(descriptor => descriptor.Position)
            .ThenBy(descriptor => descriptor.Name, StringComparer.Ordinal)
            .ToList();

        var registry = new Mock<ISurveyControlRegistry>();
        registry.Setup(service => service.GetControls()).Returns(controls);

        return new SurveyDefinitionSchemaBuilder(registry.Object, []);
    }
}
