using CrestApps.OrchardCore.ThemeDesigner.ViewModels;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.ThemeDesigner.Drivers;

/// <summary>
/// The editor of a front-end or admin template of the draft.
/// </summary>
internal sealed class ThemeTemplateEditDisplayDriver : DisplayDriver<ThemeTemplateEditViewModel>
{
    private static readonly LocalizationSource _templateSource = LocalizationSource.Create<ThemeTemplateEditDisplayDriver>("The template");

    public override IDisplayResult Edit(ThemeTemplateEditViewModel model, BuildEditorContext context)
        => Initialize<ThemeTemplateEditViewModel>("ThemeTemplateFields_Edit", fields => Populate(model, fields))
            .Location(l => l.Zone("Content", "1").Card(_templateSource, "10"));

    public override async Task<IDisplayResult> UpdateAsync(ThemeTemplateEditViewModel model, UpdateEditorContext context)
    {
        await context.Updater.TryUpdateModelAsync(model, Prefix, m => m.Name, m => m.Description, m => m.Content);

        return Edit(model, context);
    }

    // The fields keep the names the page posts, which the controller reports errors against.
    protected override void BuildPrefix(ThemeTemplateEditViewModel model, string htmlFieldPrefix)
    {
        Prefix = htmlFieldPrefix ?? string.Empty;
    }

    private static void Populate(ThemeTemplateEditViewModel source, ThemeTemplateEditViewModel fields)
    {
        fields.IsNew = source.IsNew;
        fields.Kind = source.Kind;
        fields.Name = source.Name;
        fields.Description = source.Description;
        fields.Content = source.Content;
    }
}
