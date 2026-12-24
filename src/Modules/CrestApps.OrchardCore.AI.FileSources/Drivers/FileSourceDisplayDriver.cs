using CrestApps.Core;
using CrestApps.Core.AI.DataSources;
using CrestApps.Core.AI.Deployments;
using CrestApps.Core.AI.Ingestion;
using CrestApps.Core.AI.FileSources;
using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.FileSources.Services;
using CrestApps.OrchardCore.AI.FileSources.ViewModels;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Localization;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.AI.FileSources.Drivers;

/// <summary>
/// Display driver for the fields every file source connector shares: name, target File data source,
/// enabled flag, schedule, and what ingestion is allowed to spend on each file it reads.
/// </summary>
/// <remarks>
/// Every record it is given is a file source, because a file source is its own record in its own store.
/// Which connector reads it decides only which of the connector-specific drivers adds its own section.
/// </remarks>
internal sealed class FileSourceDisplayDriver : DisplayDriver<FileSource>
{
    private static readonly LocalizationSource _ingestionSource = LocalizationSource.Create<FileSourceDisplayDriver>("Ingestion");
    private static readonly LocalizationSource _figuresSource = LocalizationSource.Create<FileSourceDisplayDriver>("Figures");

    private readonly IAIDataSourceStore _dataSourceStore;
    private readonly IAIDeploymentManager _deploymentManager;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="FileSourceDisplayDriver"/> class.
    /// </summary>
    /// <param name="dataSourceStore">The AI data source store.</param>
    /// <param name="deploymentManager">The AI deployment manager.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public FileSourceDisplayDriver(
        IAIDataSourceStore dataSourceStore,
        IAIDeploymentManager deploymentManager,
        IStringLocalizer<FileSourceDisplayDriver> stringLocalizer)
    {
        _dataSourceStore = dataSourceStore;
        _deploymentManager = deploymentManager;
        S = stringLocalizer;
    }

    public override Task<IDisplayResult> DisplayAsync(FileSource fileSource, BuildDisplayContext context)
    {
        // The row's classes and attributes are rendered on its row element, in both admin list layouts.
        if (context.DisplayType is OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid
            && context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
            rowShape.Attributes["data-filter-value"] = fileSource.DisplayText?.ToLowerInvariant() ?? string.Empty;
        }

        return CombineAsync(
            View("FileSource_Checkbox_SummaryAdmin", fileSource)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Checkbox:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Select:1"),
            View("FileSource_Fields_SummaryAdmin", fileSource)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("FileSource_LastRun_SummaryAdmin", fileSource)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Description:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "LastRun:1"),
            View("FileSource_Buttons_SummaryAdmin", fileSource).Location("Actions:5"),
            View("FileSource_DefaultTags_SummaryAdmin", fileSource)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Connector:5"),
            View("FileSource_DefaultMeta_SummaryAdmin", fileSource)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Meta:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Modified:5"),
            View("FileSource_ActionsMenu_SummaryAdmin", fileSource).Location("ActionsMenu:10")
        );
    }

    public override IDisplayResult Edit(FileSource fileSource, BuildEditorContext context)
    {
        return Combine(
            Initialize<FileSourceFieldsViewModel>("FileSourceGeneral_Edit", model => PopulateAsync(fileSource, model))
                .Location(l => l.Zone("Content", "1").Card(CommonLocalizationSources.General, "10")),
            Initialize<FileSourceFieldsViewModel>("FileSourceIngestion_Edit", model => PopulateAsync(fileSource, model))
                .Location(l => l.Zone("Content", "1.1").Card(_ingestionSource, "20")),
            Initialize<FileSourceFieldsViewModel>("FileSourceFigures_Edit", model => PopulateAsync(fileSource, model))
                .Location(l => l.Zone("Content", "1.2").Card(_figuresSource, "30")));
    }

    private async ValueTask PopulateAsync(FileSource fileSource, FileSourceFieldsViewModel model)
    {
        model.DisplayText = fileSource.DisplayText;
        model.AIDataSourceId = fileSource.AIDataSourceId;
        model.Enabled = fileSource.Enabled;
        model.ReindexIntervalMinutes = fileSource.ReindexIntervalMinutes;

        var metadata = fileSource.GetOrCreate<FileSourceMetadata>();
        model.FigureMode = metadata.FigureMode;
        model.VisionDeploymentName = metadata.VisionDeploymentName;
        model.UtilityDeploymentName = metadata.UtilityDeploymentName;
        model.MaxFigureDescriptionsPerDocument = metadata.MaxFigureDescriptionsPerDocument;
        model.MaxItemsPerRun = metadata.MaxItemsPerRun;
        model.Language = metadata.Language;

        var dataSources = await _dataSourceStore.GetAsync(AIDataSourceSourceTypes.File);

        model.DataSources = dataSources
            .OrderBy(dataSource => dataSource.DisplayText, StringComparer.OrdinalIgnoreCase)
            .Select(dataSource => new SelectListItem(dataSource.DisplayText, dataSource.ItemId))
            .ToArray();

        model.HasDataSources = model.DataSources.Any();

        // Each menu is filtered to the slot its role needs. Offering every deployment let a model
        // that cannot read a picture be chosen as the one that describes figures, which is not a
        // cheaper setting -- it is one that describes nothing.
        model.VisionDeployments = await _deploymentManager.GetSelectListBySlotAsync(AIDeploymentSlotNames.Vision);
        model.UtilityDeployments = await _deploymentManager.GetSelectListBySlotAsync(AIDeploymentSlotNames.Utility);

        model.HasVisionDeployments = model.VisionDeployments.Any();
        model.HasUtilityDeployments = model.UtilityDeployments.Any();

        model.FigureModes =
        [
            new SelectListItem(S["Auto - describe a figure when it looks worth describing"], nameof(FigureProcessingMode.Auto)),
            new SelectListItem(S["All - describe every figure that is kept"], nameof(FigureProcessingMode.All)),
            new SelectListItem(S["Off - ignore figures entirely"], nameof(FigureProcessingMode.Off)),
        ];
    }

    public override async Task<IDisplayResult> UpdateAsync(FileSource fileSource, UpdateEditorContext context)
    {
        var model = new FileSourceFieldsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        if (string.IsNullOrWhiteSpace(model.DisplayText))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.DisplayText), S["The name is required."]);
        }

        if (string.IsNullOrWhiteSpace(model.AIDataSourceId))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.AIDataSourceId), S["A target file data source is required."]);
        }

        if (model.ReindexIntervalMinutes is < 1)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.ReindexIntervalMinutes), S["The re-read interval must be a positive number of minutes."]);
        }

        if (model.MaxFigureDescriptionsPerDocument < 0)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.MaxFigureDescriptionsPerDocument), S["The figure limit cannot be negative."]);
        }

        if (model.MaxItemsPerRun is < 1)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.MaxItemsPerRun), S["The number of items per run must be a positive number."]);
        }

        fileSource.DisplayText = model.DisplayText?.Trim();
        fileSource.AIDataSourceId = model.AIDataSourceId?.Trim();
        fileSource.Enabled = model.Enabled;
        fileSource.ReindexIntervalMinutes = model.ReindexIntervalMinutes;

        fileSource.Put(new FileSourceMetadata
        {
            FigureMode = model.FigureMode,
            VisionDeploymentName = Trimmed(model.VisionDeploymentName),
            UtilityDeploymentName = Trimmed(model.UtilityDeploymentName),
            MaxFigureDescriptionsPerDocument = Math.Max(0, model.MaxFigureDescriptionsPerDocument),
            MaxItemsPerRun = model.MaxItemsPerRun,
            Language = Trimmed(model.Language),
        });

        return Edit(fileSource, context);
    }

    private static string Trimmed(string value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
