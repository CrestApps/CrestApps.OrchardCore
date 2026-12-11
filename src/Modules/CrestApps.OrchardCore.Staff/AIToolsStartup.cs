using CrestApps.Core.AI;
using CrestApps.OrchardCore.Staff.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Staff;

/// <summary>
/// Adds the staff search and reporting line AI tools when AI is on. Both read the caller from the chat (<c>IUserAccessor</c>)
/// and answer what the Staff list and the staff profile show them.
/// </summary>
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
        services.AddCoreAITool<FindStaffTool>(FindStaffTool.ToolName)
            .WithTitle(S["Find Staff"])
            .WithDescription(S["Finds the people who work for the business by name, job title, team, capability, status or id, with paging, as the Staff list does; a manager sees the people they manage."])
            .WithCategory(S["Staff"])
            .Selectable();

        services.AddCoreAITool<ReportingLineTool>(ReportingLineTool.ToolName)
            .WithTitle(S["Get Staff Reporting Line"])
            .WithDescription(S["Gives who a person reports to and who reports to them: the signed-in person's own line, or that of someone they may see."])
            .WithCategory(S["Staff"])
            .Selectable();
    }
}
