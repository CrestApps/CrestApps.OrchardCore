using CrestApps.OrchardCore.ContentTransfer.Models;
using CrestApps.OrchardCore.ContentTransfer.ViewModels;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.ContentTypes.Editors;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using Microsoft.Extensions.Localization;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.ContentTransfer.Drivers;

public sealed class ContentTypeTransferSettingsDisplayDriver : ContentTypeDefinitionDisplayDriver
{
    private static readonly LocalizationSource _bulkImportAndExportSource = LocalizationSource.Create<ContentTypeTransferSettingsDisplayDriver>("Bulk import and export");

    internal readonly IStringLocalizer S;

    public ContentTypeTransferSettingsDisplayDriver(IStringLocalizer<ContentTypeTransferSettingsDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(ContentTypeDefinition contentTypeDefinition, BuildEditorContext context)
    {
        return Initialize<ContentTypeTransferSettingsViewModels>("ContentTypeTransferSettings_Edit", model =>
        {
            var settings = contentTypeDefinition.GetSettings<ContentTypeTransferSettings>();
            model.AllowBulkImport = settings.AllowBulkImport;
            model.AllowBulkExport = settings.AllowBulkExport;
        }).Location(l => l.Zone("Content", "5").Card(_bulkImportAndExportSource, "50"));
    }

    public override async Task<IDisplayResult> UpdateAsync(ContentTypeDefinition contentTypeDefinition, UpdateTypeEditorContext context)
    {
        var model = new ContentTypeTransferSettingsViewModels();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        context.Builder.WithSettings(new ContentTypeTransferSettings
        {
            AllowBulkImport = model.AllowBulkImport,
            AllowBulkExport = model.AllowBulkExport,
        });

        return Edit(contentTypeDefinition, context);
    }
}
