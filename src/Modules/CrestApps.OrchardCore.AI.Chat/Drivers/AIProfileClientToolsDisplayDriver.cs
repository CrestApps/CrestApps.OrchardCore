using CrestApps.Core;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.AI.Chat.ViewModels;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.AI.Chat.Drivers;

/// <summary>
/// The "Allow tools declared by the browser" choice of chat profiles (<see cref="AIClientToolSettings"/> in the
/// profile's settings), off by default.
/// </summary>
internal sealed class AIProfileClientToolsDisplayDriver : DisplayDriver<AIProfile>
{
    /// <summary>
    /// The card the choice is shown in, on profiles and on profile templates.
    /// </summary>
    internal static readonly LocalizationSource CardName = LocalizationSource.Create<AIProfileClientToolsDisplayDriver>("Tools of the client");

    /// <inheritdoc/>
    public override IDisplayResult Edit(AIProfile profile, BuildEditorContext context)
    {
        return Initialize<AIClientToolsViewModel>("AIClientTools_Edit", model =>
        {
            model.AllowClientTools = profile.TryGetSettings<AIClientToolSettings>(out var settings) && settings.AllowClientTools;
        }).Location(l => l.Zone("Content", "1").Card(CardName, "105"))
        .RenderWhen(() => Task.FromResult(profile.Type == AIProfileType.Chat));
    }

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(AIProfile profile, UpdateEditorContext context)
    {
        var model = new AIClientToolsViewModel();

        // A profile that is not a chat, or became one in this post, had no card: it posts nothing and stays off.
        if (profile.Type == AIProfileType.Chat)
        {
            await context.Updater.TryUpdateModelAsync(model, Prefix);
        }

        profile.AlterSettings<AIClientToolSettings>(settings => settings.AllowClientTools = model.AllowClientTools);

        return Edit(profile, context);
    }
}
