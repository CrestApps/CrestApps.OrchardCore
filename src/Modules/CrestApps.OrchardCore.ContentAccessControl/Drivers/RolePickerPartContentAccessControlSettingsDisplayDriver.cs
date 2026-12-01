using CrestApps.OrchardCore.ContentAccessControl.Migrations;
using CrestApps.OrchardCore.ContentAccessControl.ViewModels;
using CrestApps.OrchardCore.Roles.Core.Models;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.ContentTypes.Editors;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Environment.Shell.Scope;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.ContentAccessControl.Drivers;

internal sealed class RolePickerPartContentAccessControlSettingsDisplayDriver : ContentTypePartDefinitionDisplayDriver<RolePickerPart>
{
    internal readonly IStringLocalizer S;

    public RolePickerPartContentAccessControlSettingsDisplayDriver(IStringLocalizer<RolePickerPartContentAccessControlSettingsDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(ContentTypePartDefinition contentTypePartDefinition, BuildEditorContext context)
    {
        return Initialize<RolePickerPartContentAccessControlSettingsViewModel>("RolePickerPartContentAccessControlSettings_Edit", model =>
        {
            var settings = contentTypePartDefinition.GetSettings<RolePickerPartContentAccessControlSettings>();

            model.IsContentRestricted = settings.IsContentRestricted;
        }).Location(l => l.Zone("Content", "6").Card(S["Access Control"], "60"));
    }

    public override async Task<IDisplayResult> UpdateAsync(ContentTypePartDefinition contentTypePartDefinition, UpdateTypePartEditorContext context)
    {
        var model = new RolePickerPartContentAccessControlSettingsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        context.Builder.WithSettings(
            new RolePickerPartContentAccessControlSettings
            {
                IsContentRestricted = model.IsContentRestricted,
            });

        // The roles of the type's items are indexed when an item is saved: turning the restriction on or off indexes
        // them again once the type is saved, so lists and searches filter them (or stop filtering them) at once.
        if (model.IsContentRestricted != contentTypePartDefinition.GetSettings<RolePickerPartContentAccessControlSettings>().IsContentRestricted &&
            contentTypePartDefinition.ContentTypeDefinition?.Name is { Length: > 0 } contentType)
        {
            ShellScope.AddDeferredTask(scope => ContentAccessControlMigrations.IndexItemsAsync(scope.ServiceProvider, [contentType]));
        }

        return Edit(contentTypePartDefinition, context);
    }
}
