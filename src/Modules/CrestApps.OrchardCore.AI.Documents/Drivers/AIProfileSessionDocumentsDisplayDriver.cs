using CrestApps.Core;
using CrestApps.Core.AI.Documents.Models;
using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.AI.Documents.ViewModels;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.AI.Documents.Drivers;

internal sealed class AIProfileSessionDocumentsDisplayDriver : DisplayDriver<AIProfile>
{
    private static readonly LocalizationSource _knowledgeSource = LocalizationSource.Create<AIProfileSessionDocumentsDisplayDriver>("Knowledge");
    private static readonly LocalizationSource _documentsSource = LocalizationSource.Create<AIProfileSessionDocumentsDisplayDriver>("Documents");

    private readonly ISiteService _siteService;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIProfileSessionDocumentsDisplayDriver"/> class.
    /// </summary>
    /// <param name="siteService">The site service.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIProfileSessionDocumentsDisplayDriver(
        ISiteService siteService,
        IStringLocalizer<AIProfileSessionDocumentsDisplayDriver> stringLocalizer)
    {
        _siteService = siteService;
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(AIProfile profile, BuildEditorContext context)
    {
        return Initialize<EditAIProfileSessionDocumentsViewModel>("AIProfileSessionDocuments_Edit", async model =>
        {
            var metadata = profile.GetOrCreate<AIProfileSessionDocumentsMetadata>();
            model.AllowSessionDocuments = metadata.AllowSessionDocuments;
            model.AllowSessionImageUploads = metadata.AllowSessionImageUploads;

            var settings = await _siteService.GetSettingsAsync<InteractionDocumentSettings>();
            model.HasIndexProfile = !string.IsNullOrEmpty(settings.IndexProfileName);
        }).Location(l => l.Zone("Content", "2").Tab(_knowledgeSource, "2").Card(_documentsSource, "20"));
    }

    public override async Task<IDisplayResult> UpdateAsync(AIProfile profile, UpdateEditorContext context)
    {
        var model = new EditAIProfileSessionDocumentsViewModel();
        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var metadata = profile.GetOrCreate<AIProfileSessionDocumentsMetadata>();
        metadata.AllowSessionDocuments = model.AllowSessionDocuments;
        metadata.AllowSessionImageUploads = model.AllowSessionImageUploads;
        profile.Put(metadata);

        return Edit(profile, context);
    }
}
