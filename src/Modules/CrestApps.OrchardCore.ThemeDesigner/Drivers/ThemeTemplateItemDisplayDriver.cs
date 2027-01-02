using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.ViewModels;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.ThemeDesigner.Drivers;

/// <summary>
/// The editor of a front-end or admin template.
/// </summary>
internal sealed class ThemeTemplateItemDisplayDriver : DisplayDriver<ThemeProfileItem>
{
    private static readonly LocalizationSource _templateSource = LocalizationSource.Create<ThemeTemplateItemDisplayDriver>("The template");

    public override IDisplayResult Edit(ThemeProfileItem item, BuildEditorContext context)
        => !ThemeProfileItemKinds.IsTemplate(item.Kind) ? null : Initialize<ThemeTemplateEditViewModel>("ThemeTemplateFields_Edit", fields =>
        {
            fields.IsNew = context.IsNew;
            fields.Name = item.Name;
            fields.Description = item.Description;
            fields.Content = item.Content;
        }).Location(l => l.Zone("Content", "1").Card(_templateSource, "10"));

    public override async Task<IDisplayResult> UpdateAsync(ThemeProfileItem item, UpdateEditorContext context)
    {
        if (!ThemeProfileItemKinds.IsTemplate(item.Kind))
        {
            return null;
        }

        var model = new ThemeTemplateEditViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        item.Name = model.Name?.Trim();
        item.Description = model.Description;
        item.Content = model.Content;

        return Edit(item, context);
    }

    // The fields are the page's own, so they keep their plain names.
    protected override void BuildPrefix(ThemeProfileItem item, string htmlFieldPrefix)
    {
        Prefix = htmlFieldPrefix ?? string.Empty;
    }
}
