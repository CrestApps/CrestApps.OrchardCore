using CrestApps.Core.AI;
using CrestApps.OrchardCore.Learning.Packages.AITools;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Packages;

/// <summary>
/// Registers the package import AI tool when Learning SCORM Packages and the Orchard Core AI Agent feature are on. It
/// imports a package that is in the media library into a package course item, as the Upload package page does.
/// </summary>
[Feature(PackagesConstants.Features.Scorm)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIToolsStartup(IStringLocalizer<AIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<ImportLearningPackageTool>(ImportLearningPackageTool.TheName)
            .WithTitle(S["Import Learning Package"])
            .WithDescription(S["Imports a SCORM, cmi5 or IMS content package from the media library into a package course item, saved as a draft."])
            .WithCategory(S["Learning"])
            .Selectable()
            .AsWrite();
    }
}
