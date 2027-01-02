using CrestApps.OrchardCore.SiteResources.Models;
using CrestApps.OrchardCore.SiteResources.Services;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.ViewModels;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.ThemeDesigner.Drivers;

/// <summary>
/// The editor of a stylesheet or script: the fields the Site Resources feature gives every module that edits one.
/// </summary>
internal sealed class ThemeResourceItemDisplayDriver : DisplayDriver<ThemeProfileItem>
{
    private readonly IDisplayManager<SiteResource> _resourceDisplayManager;
    private readonly SiteResourceValidator _validator;

    public ThemeResourceItemDisplayDriver(
        IDisplayManager<SiteResource> resourceDisplayManager,
        SiteResourceValidator validator)
    {
        _resourceDisplayManager = resourceDisplayManager;
        _validator = validator;
    }

    public override async Task<IDisplayResult> EditAsync(ThemeProfileItem item, BuildEditorContext context)
        => !ThemeProfileItemKinds.IsResource(item.Kind)
            ? null
            : Show(await _resourceDisplayManager.BuildEditorAsync(GetResource(item), context.Updater, context.IsNew));

    public override async Task<IDisplayResult> UpdateAsync(ThemeProfileItem item, UpdateEditorContext context)
    {
        if (!ThemeProfileItemKinds.IsResource(item.Kind))
        {
            return null;
        }

        var resource = GetResource(item);
        var editor = await _resourceDisplayManager.UpdateEditorAsync(resource, context.Updater, context.IsNew);

        // What is wrong with it on its own is shown at the field. The rest is checked when it is saved.
        foreach (var error in _validator.Validate(resource, []))
        {
            context.Updater.ModelState.AddModelError($"{nameof(SiteResource)}.{error.MemberNames.FirstOrDefault()}", error.ErrorMessage);
        }

        item.Name = resource.Name;
        item.Description = resource.Description;

        return Show(editor);
    }

    private static SiteResource GetResource(ThemeProfileItem item)
    {
        item.Resource ??= new SiteResource();

        // The kind of item was chosen when it was added, and what publishes and compares it goes by that.
        item.Resource.Type = item.Kind == ThemeProfileItemKinds.Script ? SiteResourceType.Script : SiteResourceType.Stylesheet;
        item.Resource.HasFixedType = true;

        // The editor shows the address of a resource with a version, and a profile's isn't served there.
        item.Resource.Version = null;

        return item.Resource;
    }

    private ShapeResult Show(IShape editor)
        => Initialize<ThemeNestedEditorViewModel>("ThemeNestedEditor_Edit", model => model.Editor = editor).Location("Content:1");
}
