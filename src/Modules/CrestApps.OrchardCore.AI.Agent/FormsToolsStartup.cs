using CrestApps.Core.AI;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Agent.Forms;
using CrestApps.OrchardCore.AI.Agent.Forms.Access;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Agent;

/// <summary>
/// Registers the tool that adds a working form to a page, when the features the form is made of are on: the form widgets
/// and the workflows that a request starts.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Contents, OrchardCoreFeatureIds.ContentTypes, OrchardCoreFeatureIds.Forms, OrchardCoreFeatureIds.WorkflowsHttp)]
public sealed class FormsToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="FormsToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public FormsToolsStartup(IStringLocalizer<FormsToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<AddFormToContentItemTool>(AddFormToContentItemTool.TheName)
            .WithTitle(S["Add form to content item"])
            .WithDescription(S["Adds a form that works to a page: the form widgets, and a workflow that checks the required fields, keeps or e-mails each message and thanks the visitor."])
            .WithCategory(S["Content management"])

            // The workflow is live at once and takes what visitors send: a person approves it.
            .AsSecurity()
            .RequirePolicy<AddFormPolicy>()
            .Selectable();
    }
}
