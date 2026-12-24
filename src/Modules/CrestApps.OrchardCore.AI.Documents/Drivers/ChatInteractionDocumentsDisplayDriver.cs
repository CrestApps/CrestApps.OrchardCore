using CrestApps.Core;
using CrestApps.Core.AI.Deployments;
using CrestApps.Core.AI.Documents.Models;
using CrestApps.Core.AI.Models;
using CrestApps.Core.Infrastructure.Indexing;
using CrestApps.OrchardCore.AI.Documents.Services;
using CrestApps.OrchardCore.AI.Documents.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Indexing;
using OrchardCore.Localization;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.AI.Documents.Drivers;

/// <summary>
/// Display driver for document uploads in chat interactions.
/// Shows for all providers to enable RAG (Retrieval Augmented Generation) functionality.
/// Documents are embedded and indexed, then searched during chat to provide context.
/// </summary>
internal sealed class ChatInteractionDocumentsDisplayDriver : DisplayDriver<ChatInteraction>
{
    private static readonly LocalizationSource _knowledgeSource = LocalizationSource.Create<ChatInteractionDocumentsDisplayDriver>("Knowledge");
    private static readonly LocalizationSource _documentsSource = LocalizationSource.Create<ChatInteractionDocumentsDisplayDriver>("Documents");

    private readonly ISiteService _siteService;
    private readonly IIndexProfileStore _indexProfileStore;
    private readonly IAIDeploymentManager _deploymentManager;
    private readonly IServiceProvider _serviceProvider;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ChatInteractionDocumentsDisplayDriver"/> class.
    /// </summary>
    /// <param name="siteService">The site service.</param>
    /// <param name="indexProfileStore">The index profile store.</param>
    /// <param name="deploymentManager">The AI deployment manager.</param>
    /// <param name="serviceProvider">The service provider.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ChatInteractionDocumentsDisplayDriver(
        ISiteService siteService,
        IIndexProfileStore indexProfileStore,
        IAIDeploymentManager deploymentManager,
        IServiceProvider serviceProvider,
        IStringLocalizer<ChatInteractionDocumentsDisplayDriver> stringLocalizer)
    {
        _siteService = siteService;
        _indexProfileStore = indexProfileStore;
        _deploymentManager = deploymentManager;
        _serviceProvider = serviceProvider;
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(ChatInteraction interaction, BuildEditorContext context)
    {
        return Initialize<ChatInteractionDocumentsViewModel>("ChatInteractionDocuments_Edit", async model =>
        {
            model.ItemId = interaction.ItemId;
            model.Documents = interaction.Documents ?? [];

            var documentsMetadata = interaction.GetOrCreate<DocumentsMetadata>();
            model.DocumentRetrievalMode = documentsMetadata.RetrievalMode;
            model.DocumentRetrievalModes = DocumentRetrievalModeSelectListBuilder.Build(S, model.DocumentRetrievalMode);

            var settings = await _siteService.GetSettingsAsync<InteractionDocumentSettings>();
            model.AllowDocumentUploads = settings.AllowDocumentUploads;
            model.AllowImageUploads = settings.AllowImageUploads;
            model.IndexProfileName = settings.IndexProfileName;
            model.HasIndexProfile = !string.IsNullOrEmpty(settings.IndexProfileName);
            model.VisionEnabled = await _deploymentManager.ResolveSlotAsync(AIDeploymentSlotNames.Vision) != null;

            if (model.HasIndexProfile)
            {
                // Check if the index profile has a valid embedding search service
                var indexProfile = await _indexProfileStore.FindByNameAsync(settings.IndexProfileName);

                if (indexProfile != null)
                {
                    // Check if there's a keyed service registered for this provider
                    var searchService = _serviceProvider.GetKeyedService<IVectorSearchService>(indexProfile.ProviderName);
                    model.HasVectorSearchService = searchService != null;
                }
            }
        }).Location(l => l.Zone("Parameters", "6").Tab(_knowledgeSource, "3").Card(_documentsSource, "20"));
    }

    public override async Task<IDisplayResult> UpdateAsync(ChatInteraction interaction, UpdateEditorContext context)
    {
        var model = new ChatInteractionDocumentsViewModel();
        await context.Updater.TryUpdateModelAsync(model, Prefix);

        interaction.Alter<DocumentsMetadata>(metadata =>
        {
            metadata.RetrievalMode = model.DocumentRetrievalMode;

            // An interaction has no ceiling of its own any more -- it uses the site's. Cleared rather than
            // left alone so an interaction saved under an older build stops overriding the site default
            // with a value no screen can show or change.
            metadata.MaxIndexableCharacters = null;
        });

        // Documents are uploaded via minimal API endpoints, so we just return the current view
        // The actual document handling happens in UploadDocumentEndpoint and RemoveDocumentEndpoint

        return Edit(interaction, context);
    }
}
