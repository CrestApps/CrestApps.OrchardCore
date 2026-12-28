using CrestApps.Core;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.AI.Chat.ViewModels;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.AI.Chat.Drivers;

/// <summary>
/// The "Allow tools declared by the browser" choice of profile templates, given to the profiles made from them.
/// </summary>
internal sealed class AIProfileTemplateClientToolsDisplayDriver : DisplayDriver<AIProfileTemplate>
{
    /// <inheritdoc/>
    public override IDisplayResult Edit(AIProfileTemplate template, BuildEditorContext context)
    {
        return Initialize<AIClientToolsViewModel>("AIClientTools_Edit", model =>
        {
            model.AllowClientTools = template.TryGet<AIClientToolSettings>(out var settings) && settings.AllowClientTools;
        }).Location(l => l.Zone("Content", "1").Card(AIProfileClientToolsDisplayDriver.CardName, "105"))
        .RenderWhen(() => Task.FromResult(template.Source == AITemplateSources.Profile));
    }

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(AIProfileTemplate template, UpdateEditorContext context)
    {
        if (template.Source != AITemplateSources.Profile)
        {
            return null;
        }

        var model = new AIClientToolsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        template.Put(new AIClientToolSettings { AllowClientTools = model.AllowClientTools });

        return Edit(template, context);
    }
}
