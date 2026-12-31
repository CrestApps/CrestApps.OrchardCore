using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.AI.Chat.Models;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Models;

namespace CrestApps.OrchardCore.AI.Chat.Handlers;

/// <summary>
/// Shows a new chat profile built from a template on the admin menu, as the profile editor does for a new chat profile. A
/// template that says whether its profiles are on the menu keeps its choice, and a profile the site already has stays as
/// it is.
/// </summary>
internal sealed class AIProfileMenuTemplateApplicationHandler : IAIProfileTemplateApplicationHandler
{
    /// <inheritdoc />
    public Task AppliedAsync(AIProfileTemplateAppliedContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.IsNew &&
            context.Profile.Type == AIProfileType.Chat &&
            !context.Profile.TryGetSettings<AIChatProfileSettings>(out _))
        {
            context.Profile.AlterSettings<AIChatProfileSettings>(settings => settings.IsOnAdminMenu = true);
        }

        return Task.CompletedTask;
    }
}
