using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.AI.ViewModels;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.AI.Tools.Drivers;

/// <summary>
/// Shows, on a profile whose saved settings let some kinds of tools run without asking, which kinds do, and lets an
/// editor make them ask again. Only an API, a recipe or a restored version sets it, so a profile that asks shows nothing.
/// </summary>
internal sealed class AIProfileToolApprovalDisplayDriver : DisplayDriver<AIProfile>
{
    private static readonly LocalizationSource _capabilitiesSource = LocalizationSource.Create<AIProfileToolApprovalDisplayDriver>("Capabilities");
    private static readonly LocalizationSource _agentsAndToolsSource = LocalizationSource.Create<AIProfileToolApprovalDisplayDriver>("Agents and tools");

    /// <inheritdoc/>
    public override IDisplayResult Edit(AIProfile profile, BuildEditorContext context)
    {
        var kinds = AIToolApprovalProfileAccessCheck.GetKindsRunWithoutAsking(profile);

        // A copy, or a profile made from a template, is saved without the setting: its tools ask.
        if (kinds.Count == 0 || context?.IsNew == true)
        {
            return null;
        }

        return Initialize<AIProfileToolApprovalViewModel>("AIProfileToolApproval_Edit", model => model.Kinds = kinds)
            .Location(l => l.Zone("Content", "6").Tab(_capabilitiesSource, "8").Card(_agentsAndToolsSource, "10"));
    }

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(AIProfile profile, UpdateEditorContext context)
    {
        if (AIToolApprovalProfileAccessCheck.GetKindsRunWithoutAsking(profile).Count == 0)
        {
            return null;
        }

        var model = new AIProfileToolApprovalViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        if (model.AskAgain)
        {
            var settings = profile.GetSettings<AIToolApprovalSettings>();
            settings.SetRunAllWithoutAsking(false);

            // CrestApps.Core clears the kinds that always ask. Tools that publish are of the kind that writes.
            foreach (var key in settings.Kinds.Keys.Where(key => Enum.TryParse<AIToolKind>(key, ignoreCase: true, out var kind) && kind == AIToolKind.Write).ToList())
            {
                settings.Kinds.Remove(key);
            }

            profile.WithSettings(settings);
        }

        return Edit(profile, context);
    }
}
