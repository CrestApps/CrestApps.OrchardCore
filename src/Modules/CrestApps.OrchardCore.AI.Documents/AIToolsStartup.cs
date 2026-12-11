using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Documents.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Documents;

/// <summary>
/// Registers the AI tool that lists an AI profile's documents, when the AI Documents for Profiles feature is on.
/// </summary>
[Feature(AIConstants.Feature.ProfileDocuments)]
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

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<AddAIProfileDocumentTool>(AddAIProfileDocumentTool.TheName)
            .WithTitle(S["Add AI Profile Document"])
            .WithDescription(S["Adds knowledge from an authorized media file or a document in the caller's current chat. People using the profile may see its contents."])
            .WithCategory(S["AI Knowledge"])
            .AsWrite()
            .RequireApproval()
            .Selectable();

        services.AddCoreAITool<RemoveAIProfileDocumentTool>(RemoveAIProfileDocumentTool.TheName)
            .WithTitle(S["Remove AI Profile Document"])
            .WithDescription(S["Removes a document and its indexed chunks from one AI profile."])
            .WithCategory(S["AI Knowledge"])
            .AsDestructive()
            .RequireApproval()
            .Selectable();

        services.AddCoreAITool<ListAIProfileDocumentsTool>(ListAIProfileDocumentsTool.TheName)
            .WithTitle(S["List AI Profile Documents"])
            .WithDescription(S["Lists the documents an AI profile answers from, with file name, type and size. Use it to see what knowledge a profile has before adding or removing a document."])
            .WithCategory(S["AI Knowledge"])
            .Selectable();
    }
}
