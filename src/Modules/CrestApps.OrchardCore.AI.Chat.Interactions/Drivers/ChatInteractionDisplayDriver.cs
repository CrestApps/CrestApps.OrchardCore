using CrestApps.Core.AI.Chat;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Orchestration;
using CrestApps.OrchardCore.AI.Chat.Interactions.ViewModels;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Localization;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.AI.Chat.Interactions.Drivers;

/// <summary>
/// Display driver for the chat interaction shape.
/// </summary>
public sealed class ChatInteractionDisplayDriver : DisplayDriver<ChatInteraction>
{
    private static readonly LocalizationSource _instructionsSource = LocalizationSource.Create<ChatInteractionDisplayDriver>("Instructions");
    private static readonly LocalizationSource _parametersSource = LocalizationSource.Create<ChatInteractionDisplayDriver>("Parameters");

    private readonly IAuthorizationService _authorizationService;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IChatInteractionPromptStore _promptStore;
    private readonly OrchestratorOptions _orchestratorOptions;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ChatInteractionDisplayDriver"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="httpContextAccessor">The http context accessor.</param>
    /// <param name="promptStore">The prompt store.</param>
    /// <param name="orchestratorOptions">The orchestrator options.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ChatInteractionDisplayDriver(
        IAuthorizationService authorizationService,
        IHttpContextAccessor httpContextAccessor,
        IChatInteractionPromptStore promptStore,
        IOptions<OrchestratorOptions> orchestratorOptions,
        IStringLocalizer<ChatInteractionDisplayDriver> stringLocalizer)
    {
        _authorizationService = authorizationService;
        _httpContextAccessor = httpContextAccessor;
        _promptStore = promptStore;
        _orchestratorOptions = orchestratorOptions.Value;
        S = stringLocalizer;
    }

    public override IDisplayResult Display(ChatInteraction interaction, BuildDisplayContext context)
    {
        // The row's classes and attributes are rendered on its row element, in both admin list layouts.
        if (context.DisplayType is OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid
            && context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
            rowShape.Attributes["data-filter-value"] = interaction.Title?.ToLowerInvariant() ?? "untitled";
        }

        return Combine(
            View("ChatInteraction_Checkbox_SummaryAdmin", interaction)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Checkbox:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Select:1"),
            View("ChatInteraction_Fields_SummaryAdmin", interaction)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("ChatInteraction_Buttons_SummaryAdmin", interaction).Location("Actions:5"),
            View("ChatInteraction_DefaultTags_SummaryAdmin", interaction)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:5"),
            View("ChatInteraction_DefaultMeta_SummaryAdmin", interaction)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Meta:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Modified:5"),
            View("ChatInteraction_ActionsMenu_SummaryAdmin", interaction)
                .Location("ActionsMenu:10")
                .RenderWhen(async () => await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext.User, AIPermissions.DeleteChatInteraction, interaction))
        );
    }

    public override async Task<IDisplayResult> EditAsync(ChatInteraction interaction, BuildEditorContext context)
    {
        var prompts = await _promptStore.GetPromptsAsync(interaction.ItemId);

        var headerResult = Initialize<ChatInteractionCapsuleViewModel>("ChatInteractionHeader", model =>
        {
            model.Interaction = interaction;
            model.Prompts = prompts;
            model.IsNew = context.IsNew;
        }).Location("Header");

        var contentResult = Initialize<ChatInteractionCapsuleViewModel>("ChatInteractionChat", model =>
        {
            model.Interaction = interaction;
            model.Prompts = prompts;
            model.IsNew = context.IsNew;
        }).Location("Content");

        // Title is placed first in Settings tab.
        var titleResult = Initialize<EditChatInteractionTitleViewModel>("ChatInteractionTitle_Edit", model =>
        {
            model.ItemId = interaction.ItemId;
            model.Title = interaction.Title;
            model.IsNew = context.IsNew;
        }).Location(l => l.Zone("Parameters", "1").Tab(CommonLocalizationSources.Settings, "1").Card(CommonLocalizationSources.General, "1"));

        // Orchestrator selection comes after title.
        var orchestratorResult = Initialize<OrchestratorViewModel>("OrchestratorSelection_Edit", model =>
        {
            // Populate orchestrator selection when multiple orchestrators are registered.
            var orchestrators = _orchestratorOptions.GetOrchestratorDescriptors();

            if (orchestrators.Count > 1)
            {
                model.OrchestratorName = interaction.OrchestratorName;
                model.Orchestrators = orchestrators
                .Select(x => new SelectListItem(x.Value.Title ?? x.Key, x.Key))
                .ToArray();
            }
        }).Location(l => l.Zone("Parameters", "2").Tab(CommonLocalizationSources.Settings, "1").Card(CommonLocalizationSources.General, "1"));

        // Connection/Deployment at position 3 - handled by ChatInteractionConnectionDisplayDriver.
        // Copilot config at position 4 - handled by ChatInteractionCopilotDisplayDriver.
        // Data source at position 5 - handled by ChatInteractionDataSourceDisplayDriver.

        var systemInstructionsResult = Initialize<EditChatInteractionViewModel>("ChatInteractionSystemInstructions_Edit", model =>
        {
            model.ItemId = interaction.ItemId;
            model.Title = interaction.Title;
            model.ChatDeploymentName = interaction.ChatDeploymentName;
            model.ConnectionName = interaction.ConnectionName;
            model.SystemMessage = interaction.SystemMessage;
            model.IsNew = context.IsNew;
        }).Location(l => l.Zone("Parameters", "8").Tab(CommonLocalizationSources.Settings, "1").Card(_instructionsSource, "4"));

        // General parameters come after system instructions and prompt templates in the Settings tab.
        var parametersResult = Initialize<EditChatInteractionViewModel>("ChatInteractionParameters_Edit", model =>
        {
            model.ItemId = interaction.ItemId;
            model.Title = interaction.Title;
            model.ChatDeploymentName = interaction.ChatDeploymentName;
            model.ConnectionName = interaction.ConnectionName;
            model.Temperature = interaction.Temperature;
            model.TopP = interaction.TopP;
            model.FrequencyPenalty = interaction.FrequencyPenalty;
            model.PresencePenalty = interaction.PresencePenalty;
            model.MaxTokens = interaction.MaxTokens;
            model.PastMessagesCount = interaction.PastMessagesCount;
            model.ToolNames = interaction.ToolNames?.ToArray();
            model.McpConnectionIds = interaction.McpConnectionIds?.ToArray();
            model.IsNew = context.IsNew;
        }).Location(l => l.Zone("Parameters", "10").Tab(CommonLocalizationSources.Settings, "1").Card(_parametersSource, "5"));

        return Combine(headerResult, contentResult, titleResult, orchestratorResult, systemInstructionsResult, parametersResult);
    }
}
