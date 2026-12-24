using CrestApps.Core.AI.Mcp.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Mcp.ViewModels;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Protocol;
using OrchardCore.Localization;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.AI.Mcp.Drivers;

internal sealed class McpResourceDisplayDriver : DisplayDriver<McpResource>
{
    private static readonly LocalizationSource _sourceSource = LocalizationSource.Create<McpResourceDisplayDriver>("Source");

    private readonly ICatalog<McpResource> _resources;
    private readonly McpOptions _mcpOptions;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="McpResourceDisplayDriver"/> class.
    /// </summary>
    /// <param name="resources">The resources.</param>
    /// <param name="mcpOptions">The mcp options.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public McpResourceDisplayDriver(
        ICatalog<McpResource> resources,
        IOptions<McpOptions> mcpOptions,
        IStringLocalizer<McpResourceDisplayDriver> stringLocalizer)
    {
        _resources = resources;
        _mcpOptions = mcpOptions.Value;
        S = stringLocalizer;
    }

    public override Task<IDisplayResult> DisplayAsync(McpResource entry, BuildDisplayContext context)
    {
        // The row's classes and attributes are rendered on its row element, in both admin list layouts.
        if (context.DisplayType is OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid
            && context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
            rowShape.Attributes["data-filter-value"] = entry.DisplayText?.ToLowerInvariant() ?? string.Empty;
        }

        return CombineAsync(
            View("McpResource_Checkbox_SummaryAdmin", entry)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Checkbox:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Select:1"),
            View("McpResource_Fields_SummaryAdmin", entry)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("McpResource_Description_SummaryAdmin", entry)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Description:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:5"),
            View("McpResource_Buttons_SummaryAdmin", entry).Location("Actions:5"),
            View("McpResource_DefaultTags_SummaryAdmin", entry)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Type:5"),
            View("McpResource_DefaultMeta_SummaryAdmin", entry)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Meta:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Modified:5")
        );
    }

    public override IDisplayResult Edit(McpResource entry, BuildEditorContext context)
    {
        return Combine(
            Initialize<McpResourceFieldsViewModel>("McpResourceGeneral_Edit", model => Populate(entry, context.IsNew, model))
                .Location(l => l.Zone("Content", "1").Card(CommonLocalizationSources.General, "10")),
            Initialize<McpResourceFieldsViewModel>("McpResourceSource_Edit", model => Populate(entry, context.IsNew, model))
                .Location(l => l.Zone("Content", "2").Card(_sourceSource, "20")));
    }

    private void Populate(McpResource entry, bool isNew, McpResourceFieldsViewModel model)
    {
        model.IsNew = isNew;
        model.Source = entry.Source;
        model.McpPromptItemId = entry.ItemId;
        model.DisplayText = entry.DisplayText;

        // Get the supported variables from the options for this resource type.

        if (!string.IsNullOrEmpty(entry.Source) &&
            _mcpOptions.ResourceTypes.TryGetValue(entry.Source, out var typeEntry) &&
                typeEntry.SupportedVariables is not null)
        {
            model.SupportedVariables = typeEntry.SupportedVariables
            .Select(v => new McpResourceVariableViewModel
            {
                Name = v.Name,
                Description = v.Description?.Value,
            })
        .ToArray();
        }

        if (entry.Resource is not null)
        {
            // Extract the user-provided path from the full URI for editing.
            model.Path = Handlers.McpResourceHandler.ExtractPath(entry.Resource.Uri, entry.Source, entry.ItemId);
            model.Name = entry.Resource.Name;
            model.Description = entry.Resource.Description;
            model.MimeType = entry.Resource.MimeType;
        }

        // Build a URI preview for display.
        model.UriPreview = Handlers.McpResourceHandler.BuildUri(entry.Source, entry.ItemId, model.Path);
    }

    public override async Task<IDisplayResult> UpdateAsync(McpResource entry, UpdateEditorContext context)
    {
        var model = new McpResourceFieldsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        if (string.IsNullOrWhiteSpace(model.DisplayText))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.DisplayText), S["The display text is required."]);
        }

        if (string.IsNullOrWhiteSpace(model.Name))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.Name), S["The name is required."]);
        }
        else if (await Handlers.McpResourceIds.IsAnotherResourceIdAsync(_resources, entry, model.Name))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.Name), S["The name can't be the id of a resource."]);
        }

        entry.DisplayText = model.DisplayText ?? string.Empty;

        entry.Resource ??= new Resource
        {
            Uri = string.Empty,
            Name = string.Empty,
        };

        // Build the full URI from the user-provided path.
        entry.Resource.Uri = Handlers.McpResourceHandler.BuildUri(entry.Source, entry.ItemId, model.Path?.Trim());

        entry.Resource.Name = model.Name ?? string.Empty;
        entry.Resource.Title = entry.DisplayText;
        entry.Resource.Description = model.Description;
        entry.Resource.MimeType = model.MimeType;

        return Edit(entry, context);
    }
}
