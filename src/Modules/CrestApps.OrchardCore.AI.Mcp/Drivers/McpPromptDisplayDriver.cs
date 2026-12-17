using CrestApps.Core.AI.Mcp.Models;
using CrestApps.OrchardCore.AI.Mcp.ViewModels;
using Microsoft.Extensions.Localization;
using ModelContextProtocol.Protocol;
using OrchardCore.Localization;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.AI.Mcp.Drivers;

internal sealed class McpPromptDisplayDriver : DisplayDriver<McpPrompt>
{
    private static readonly LocalizationSource _argumentsSource = LocalizationSource.Create<McpPromptDisplayDriver>("Arguments");
    private static readonly LocalizationSource _messagesSource = LocalizationSource.Create<McpPromptDisplayDriver>("Messages");

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="McpPromptDisplayDriver"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public McpPromptDisplayDriver(IStringLocalizer<McpPromptDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override Task<IDisplayResult> DisplayAsync(McpPrompt entry, BuildDisplayContext context)
    {
        // The row's classes and attributes are rendered on its row element, in both admin list layouts.
        if (context.DisplayType is OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid
            && context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
            rowShape.Attributes["data-filter-value"] = entry.Name?.ToLowerInvariant() ?? string.Empty;
        }

        return CombineAsync(
            View("McpPrompt_Checkbox_SummaryAdmin", entry)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Checkbox:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Select:1"),
            View("McpPrompt_Fields_SummaryAdmin", entry)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("McpPrompt_Description_SummaryAdmin", entry)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Description:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:5"),
            View("McpPrompt_Buttons_SummaryAdmin", entry).Location("Actions:5"),
            View("McpPrompt_DefaultTags_SummaryAdmin", entry)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Arguments:5"),
            View("McpPrompt_DefaultMeta_SummaryAdmin", entry)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Meta:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Modified:5")
        );
    }

    public override IDisplayResult Edit(McpPrompt entry, BuildEditorContext context)
    {
        return Combine(
            Initialize<McpPromptFieldsViewModel>("McpPromptGeneral_Edit", model => Populate(entry, context.IsNew, model))
                .Location(l => l.Zone("Content", "1").Card(CommonLocalizationSources.General, "10")),
            Initialize<McpPromptFieldsViewModel>("McpPromptArguments_Edit", model => Populate(entry, context.IsNew, model))
                .Location(l => l.Zone("Content", "2").Card(_argumentsSource, "20")),
            Initialize<McpPromptFieldsViewModel>("McpPromptMessages_Edit", model => Populate(entry, context.IsNew, model))
                .Location(l => l.Zone("Content", "3").Card(_messagesSource, "30")));
    }

    private static void Populate(McpPrompt entry, bool isNew, McpPromptFieldsViewModel model)
    {
        model.IsNew = isNew;

        model.Name = entry.Name;

        if (entry.Prompt is not null)
        {
            model.Title = entry.Prompt.Title;
            model.Description = entry.Prompt.Description;
            model.Arguments = entry.Prompt.Arguments?.Select(a => new McpPromptArgumentViewModel
            {
                Name = a.Name,
                Title = a.Title,
                Description = a.Description,
                Required = a.Required ?? false,
            }).ToList() ?? [];
        }

        model.Messages = entry.Messages?.Select(m => new McpPromptMessageViewModel
        {
            Role = m.Role,
            Content = m.Content,
        }).ToList() ?? [];
    }

    public override async Task<IDisplayResult> UpdateAsync(McpPrompt entry, UpdateEditorContext context)
    {
        var model = new McpPromptFieldsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        if (string.IsNullOrWhiteSpace(model.Name))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.Name), S["The name is required."]);
        }

        // Validate arguments if provided
        var validArguments = model.Arguments?
            .Where(a => !string.IsNullOrWhiteSpace(a.Name))
            .ToList() ?? [];

        // Validate messages if provided. Keep rows that have content and default the role to
        // "user" when it is empty; reject any explicitly supplied role other than user/assistant.
        var validMessages = model.Messages?
            .Where(m => !string.IsNullOrWhiteSpace(m.Content))
            .ToList() ?? [];

        for (var i = 0; i < validMessages.Count; i++)
        {
            var role = validMessages[i].Role;

            if (!string.IsNullOrWhiteSpace(role) && !IsValidRole(role))
            {
                context.Updater.ModelState.AddModelError(Prefix, $"{nameof(model.Messages)}[{i}].{nameof(McpPromptMessageViewModel.Role)}", S["Message {0} must have a role of 'user' or 'assistant'.", i + 1]);
            }
        }

        var name = model.Name ?? string.Empty;

        entry.Name = name;
        entry.Prompt ??= new Prompt
        {
            Name = name,
        };

        entry.Prompt.Name = name;
        entry.Prompt.Title = model.Title;
        entry.Prompt.Description = model.Description;

        entry.Prompt.Arguments = validArguments.Select(a => new PromptArgument
        {
            Name = a.Name,
            Title = a.Title,
            Description = a.Description,
            Required = a.Required,
        }).ToList();

        entry.Messages = validMessages.Select(m => new McpPromptMessage
        {
            Role = string.IsNullOrWhiteSpace(m.Role) ? "user" : m.Role.Trim().ToLowerInvariant(),
            Content = m.Content,
        }).ToList();

        return Edit(entry, context);
    }

    private static bool IsValidRole(string role)
        => string.Equals(role, "user", StringComparison.OrdinalIgnoreCase)
            || string.Equals(role, "assistant", StringComparison.OrdinalIgnoreCase);
}
