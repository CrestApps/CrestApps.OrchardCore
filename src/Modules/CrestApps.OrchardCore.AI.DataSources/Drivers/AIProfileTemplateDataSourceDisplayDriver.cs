using CrestApps.Core;
using CrestApps.Core.AI;
using CrestApps.Core.AI.DataSources;
using CrestApps.Core.AI.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.AI.DataSources.ViewModels;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.AI.DataSources.Drivers;

internal sealed class AIProfileTemplateDataSourceDisplayDriver : DisplayDriver<AIProfileTemplate>
{
    private static readonly LocalizationSource _knowledgeSource = LocalizationSource.Create<AIProfileTemplateDataSourceDisplayDriver>("Knowledge");
    private static readonly LocalizationSource _dataSourceSource = LocalizationSource.Create<AIProfileTemplateDataSourceDisplayDriver>("Data source");

    private readonly ISiteService _siteService;
    private readonly IODataValidator _oDataValidator;
    private readonly IAIDataSourceStore _dataSourceStore;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIProfileTemplateDataSourceDisplayDriver"/> class.
    /// </summary>
    /// <param name="siteService">The site service.</param>
    /// <param name="oDataValidator">The o data validator.</param>
    /// <param name="dataSourceStore">The data source store.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIProfileTemplateDataSourceDisplayDriver(
        ISiteService siteService,
        IODataValidator oDataValidator,
        IAIDataSourceStore dataSourceStore,
        IStringLocalizer<AIProfileTemplateDataSourceDisplayDriver> stringLocalizer)
    {
        _siteService = siteService;
        _oDataValidator = oDataValidator;
        _dataSourceStore = dataSourceStore;
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(AIProfileTemplate template, BuildEditorContext context)
    {
        var dataSourceResult = Initialize<EditProfileDataSourcesViewModel>("AIProfileDataSources_Edit", async model =>
        {
            await PopulateViewModelAsync(template, model);
        }).Location(l => l.Zone("Content", "4").Tab(_knowledgeSource, "2").Card(_dataSourceSource, "10"))
        .RenderWhen(() => Task.FromResult(template.Source == AITemplateSources.Profile));

        var parametersResult = Initialize<EditProfileDataSourcesViewModel>("AIProfileDataSourceParameters_Edit", async model =>
        {
            await PopulateViewModelAsync(template, model);
        }).Location(l => l.Zone("Content", "5").Tab(_knowledgeSource, "2").Card(_dataSourceSource, "10"))
        .RenderWhen(() => Task.FromResult(template.Source == AITemplateSources.Profile));

        var retrievalParametersResult = Initialize<EditProfileDataSourcesViewModel>("AIProfileDataSourceRetrieval_Edit", async model =>
        {
            await PopulateViewModelAsync(template, model);
        }).Location(l => l.Zone("Content", "6").Tab(_knowledgeSource, "2").Card(_dataSourceSource, "10"))
        .RenderWhen(() => Task.FromResult(template.Source == AITemplateSources.Profile));

        return Combine(dataSourceResult, parametersResult, retrievalParametersResult);
    }

    public override async Task<IDisplayResult> UpdateAsync(AIProfileTemplate template, UpdateEditorContext context)
    {
        if (template.Source != AITemplateSources.Profile)
        {
            return null;
        }

        var model = new EditProfileDataSourcesViewModel();

        var metadata = template.GetOrCreate<DataSourceMetadata>();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        if (!string.IsNullOrEmpty(model.DataSourceId))
        {
            var dataSource = await _dataSourceStore.FindByIdAsync(model.DataSourceId);

            if (dataSource is null)
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(model.DataSourceId), S["Invalid data source provided."]);
            }

            metadata.DataSourceId = model.DataSourceId;
        }
        else
        {
            metadata.DataSourceId = null;
        }

        var dataSourceSettings = await _siteService.GetSettingsAsync<AIDataSourceSettings>();

        // A blank field takes the site default, so only a value the user typed is range-checked.
        var strictness = dataSourceSettings.GetStrictness(model.Strictness);
        var topN = dataSourceSettings.GetTopNDocuments(model.TopNDocuments);

        if (model.Strictness.HasValue && strictness != model.Strictness)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.Strictness),
            S["Invalid strictness value. A valid value must be between {0} and {1}.", AIDataSourceSettings.MinStrictness, AIDataSourceSettings.MaxStrictness]);
        }

        if (model.TopNDocuments.HasValue && topN != model.TopNDocuments)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.TopNDocuments),
            S["Invalid total retrieved documents value. A valid value must be between {0} and {1}.", AIDataSourceSettings.MinTopNDocuments, AIDataSourceSettings.MaxTopNDocuments]);
        }

        if (!string.IsNullOrWhiteSpace(model.Filter) && !_oDataValidator.IsValidFilter(model.Filter))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.Filter), S["Invalid filter value. It must be a valid OData filter."]);
        }

        template.Put(metadata);

        template.Alter<AIDataSourceRagMetadata>(t =>
        {
            t.Filter = model.Filter;
            t.Strictness = strictness;
            t.TopNDocuments = topN;
            t.IsInScope = model.IsInScope;
        });

        return Edit(template, context);
    }

    private async Task PopulateViewModelAsync(AIProfileTemplate template, EditProfileDataSourcesViewModel model)
    {
        var ragMetadata = template.GetOrCreate<AIDataSourceRagMetadata>();

        var dataSourceSettings = await _siteService.GetSettingsAsync<AIDataSourceSettings>();

        model.Strictness = dataSourceSettings.GetStrictness(ragMetadata.Strictness);
        model.TopNDocuments = dataSourceSettings.GetTopNDocuments(ragMetadata.TopNDocuments);
        model.IsInScope = ragMetadata.IsInScope;
        model.Filter = ragMetadata.Filter;

        var metadata = template.GetOrCreate<DataSourceMetadata>();
        model.DataSourceId = metadata.DataSourceId;
        model.DataSources = await _dataSourceStore.GetAllAsync();
    }
}
