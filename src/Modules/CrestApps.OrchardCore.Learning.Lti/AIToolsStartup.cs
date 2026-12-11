using CrestApps.Core.AI;
using CrestApps.OrchardCore.Learning.Lti.AITools;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Lti;

/// <summary>
/// Registers the external tool AI tools when External Tools and the Orchard Core AI Agent feature are on: list,
/// register or change, and delete LTI tools, with Manage external tools as the pages need.
/// </summary>
[Feature(LtiConstants.Features.ExternalTools)]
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
        services.AddCoreAITool<ListExternalToolsTool>(ListExternalToolsTool.TheName)
            .WithTitle(S["List External Tools"])
            .WithDescription(S["Lists the registered LTI tools with their settings and URLs, never the subject salt or keys."])
            .WithCategory(S["Learning"])
            .Selectable();

        services.AddCoreAITool<SaveExternalToolTool>(SaveExternalToolTool.TheName)
            .WithTitle(S["Save External Tool"])
            .WithDescription(S["Registers or changes an LTI tool: ids, URLs, redirect URIs, custom parameters, privacy level, roster and grade access, enabled."])
            .WithCategory(S["Learning"])
            .Selectable()
            .AsWrite()
            .RequireApproval();

        services.AddCoreAITool<DeleteExternalToolTool>(DeleteExternalToolTool.TheName)
            .WithTitle(S["Delete External Tool"])
            .WithDescription(S["Deletes an LTI tool and its OpenID application."])
            .WithCategory(S["Learning"])
            .Selectable()
            .AsDestructive();
    }
}
