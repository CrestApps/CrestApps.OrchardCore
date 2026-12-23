using CrestApps.Core;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Orchestration;
using CrestApps.Core.AI.Profiles;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.ViewModels;
using CrestApps.OrchardCore.Core.Liquid;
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
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.AI.Drivers;

internal sealed class AIProfileDisplayDriver : DisplayDriver<AIProfile>
{
    private static readonly LocalizationSource _instructionsSource = LocalizationSource.Create<AIProfileDisplayDriver>("Instructions");
    private static readonly LocalizationSource _parametersSource = LocalizationSource.Create<AIProfileDisplayDriver>("Parameters");

    private readonly IAIProfileStore _profileStore;
    private readonly IAuthorizationService _authorizationService;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly DefaultAIOptions _defaultAIOptions;
    private readonly OrchestratorOptions _orchestratorOptions;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIProfileDisplayDriver"/> class.
    /// </summary>
    /// <param name="profileStore">The store for retrieving AI profiles.</param>
    /// <param name="defaultAIOptions">The default AI configuration options.</param>
    /// <param name="orchestratorOptions">The orchestrator configuration options.</param>
    /// <param name="authorizationService">The authorization service for permission checks.</param>
    /// <param name="httpContextAccessor">The HTTP context accessor.</param>
    /// <param name="stringLocalizer">The string localizer for this driver.</param>
    public AIProfileDisplayDriver(
        IAIProfileStore profileStore,
        IOptions<DefaultAIOptions> defaultAIOptions,
        IOptions<OrchestratorOptions> orchestratorOptions,
        IAuthorizationService authorizationService,
        IHttpContextAccessor httpContextAccessor,
        IStringLocalizer<AIProfileDisplayDriver> stringLocalizer)
    {
        _profileStore = profileStore;
        _authorizationService = authorizationService;
        _httpContextAccessor = httpContextAccessor;
        _defaultAIOptions = defaultAIOptions.Value;
        _orchestratorOptions = orchestratorOptions.Value;
        S = stringLocalizer;
    }

    public override Task<IDisplayResult> DisplayAsync(AIProfile profile, BuildDisplayContext context)
    {
        // The row's classes and attributes are rendered on its row element, in both admin list layouts.
        if (context.DisplayType is OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid
            && context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
            rowShape.Attributes["data-filter-value"] = profile.Name?.ToLowerInvariant() ?? string.Empty;
        }

        return CombineAsync(
            View("AIProfile_Checkbox_SummaryAdmin", profile)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Checkbox:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Select:1"),
            View("AIProfile_Fields_SummaryAdmin", profile)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("AIProfile_Buttons_SummaryAdmin", profile).Location("Actions:5"),
            View("AIProfile_DefaultTags_SummaryAdmin", profile)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Type:5"),
            View("AIProfile_DefaultMeta_SummaryAdmin", profile)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Meta:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Modified:5"),
            View("AIProfile_CloneActionsMenu_SummaryAdmin", profile).Location("ActionsMenu:5")
            .RenderWhen(() => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext.User, AIPermissions.ManageAIProfiles, profile)),
            // After the chat items (5), before deleting chat history (9) and the profile (10).
            View("AIProfile_VersionsActionsMenu_SummaryAdmin", profile).Location("ActionsMenu:7")
            .RenderWhen(() => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext.User, AIPermissions.ManageAIProfiles, profile)),
            View("AIProfile_ActionsMenu_SummaryAdmin", profile).Location("ActionsMenu:10")
            .RenderWhen(async () => profile.GetSettings<AIProfileSettings>().IsRemovable && await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext.User, AIPermissions.ManageAIProfiles, profile))
        );
    }

    public override IDisplayResult Edit(AIProfile profile, BuildEditorContext context)
    {
        void PopulateProfileFields(EditProfileViewModel model)
        {
            var metadata = profile.GetOrCreate<AIProfileMetadata>();
            var agentMetadata = profile.GetOrCreate<AgentMetadata>();
            model.PromptSubject = profile.PromptSubject;
            model.PromptTemplate = profile.PromptTemplate;
            model.WelcomeMessage = profile.WelcomeMessage;
            model.Description = profile.Description;
            model.AddInitialPrompt = !string.IsNullOrEmpty(metadata.InitialPrompt);
            model.InitialPrompt = metadata.InitialPrompt;
            model.TitleType = profile.TitleType;
            model.ProfileType = profile.Type;
            model.AgentAvailability = agentMetadata?.Availability ?? AgentAvailability.OnDemand;
            model.AgentAllowToolInvocation = agentMetadata?.AllowToolInvocation ?? false;
            model.TitleTypes =
            [
                new SelectListItem(S["Set the first prompt as the title"], nameof(AISessionTitleType.InitialPrompt)),
                new SelectListItem(S["Generate a title based on the first prompt"], nameof(AISessionTitleType.Generated)),
            ];

            model.ProfileTypes =
            [
                new SelectListItem(S["Chat"], nameof(AIProfileType.Chat)),
                new SelectListItem(S["Utility"], nameof(AIProfileType.Utility)),
                new SelectListItem(S["Template generated prompt"], nameof(AIProfileType.TemplatePrompt)),
                new SelectListItem(S["Agent"], nameof(AIProfileType.Agent)),
            ];

            model.AvailabilityTypes =
            [
                new SelectListItem(S["On demand"], nameof(AgentAvailability.OnDemand)),
                new SelectListItem(S["Always available"], nameof(AgentAvailability.AlwaysAvailable)),
            ];
        }

        void PopulateParameters(ProfileMetadataViewModel model)
        {
            var metadata = profile.GetOrCreate<AIProfileMetadata>();

            // Prefer any value already on the profile (e.g. an existing profile, a cloned draft, or a
            // template-prefilled draft) and fall back to the configured defaults for a blank new profile.
            model.SystemMessage = metadata.SystemMessage;
            model.FrequencyPenalty = metadata.FrequencyPenalty ?? _defaultAIOptions.FrequencyPenalty;
            model.PastMessagesCount = metadata.PastMessagesCount ?? _defaultAIOptions.PastMessagesCount;
            model.PresencePenalty = metadata.PresencePenalty ?? _defaultAIOptions.PresencePenalty;
            model.Temperature = metadata.Temperature ?? _defaultAIOptions.Temperature;
            model.MaxTokens = metadata.MaxTokens ?? _defaultAIOptions.MaxOutputTokens;
            model.TopP = metadata.TopP ?? _defaultAIOptions.TopP;
            model.UseCaching = metadata.UseCaching;
            model.AllowCaching = _defaultAIOptions.EnableDistributedCaching;

            model.IsSystemMessageLocked = profile.GetSettings<AIProfileSettings>().LockSystemMessage;
        }

        var mainFieldsResult = Initialize<EditProfileMainFieldsViewModel>("AIProfileMainFields_Edit", model =>
        {
            model.Name = profile.Name;
            model.DisplayText = profile.DisplayText;
            model.IsNew = context.IsNew;
        }).Location(l => l.Zone("Content", "1").Card(CommonLocalizationSources.General, "1"));

        var connectionFieldResult = Initialize<EditConnectionProfileViewModel>("AIProfileConnection_Edit", model =>
        {
            var orchestrators = _orchestratorOptions.GetOrchestratorDescriptors();

            if (orchestrators.Count > 1)
            {
                model.OrchestratorName = profile.OrchestratorName;
                model.Orchestrators = orchestrators
                .Select(x => new SelectListItem(x.Value.Title ?? x.Key, x.Key))
                .ToArray();
            }
        }).Location(l => l.Zone("Content", "2").Card(CommonLocalizationSources.General, "1"));

        var generalFieldsResult = Initialize<EditProfileViewModel>("AIProfileFields_Edit", PopulateProfileFields)
            .Location(l => l.Zone("Content", "5").Card(CommonLocalizationSources.General, "1"));

        var interactionFieldsResult = Initialize<EditProfileViewModel>("AIProfileInteractionFields_Edit", PopulateProfileFields)
            .Location(l => l.Zone("Content", "6").Card(CommonLocalizationSources.General, "1"));

        var instructionFieldsResult = Initialize<EditProfileViewModel>("AIProfileInstructionFields_Edit", PopulateProfileFields)
            .Location(l => l.Zone("Content", "1").Card(_instructionsSource, "4"));

        var systemInstructionsResult = Initialize<ProfileMetadataViewModel>("AIProfileSystemInstructions_Edit", PopulateParameters)
            .Location(l => l.Zone("Content", "5").Card(_instructionsSource, "4"));

        var parametersResult = Initialize<ProfileMetadataViewModel>("AIProfileParameters_Edit", PopulateParameters)
            .Location(l => l.Zone("Content", "1").Card(_parametersSource, "5"));

        return Combine(
            mainFieldsResult,
            connectionFieldResult,
            generalFieldsResult,
            interactionFieldsResult,
            instructionFieldsResult,
            systemInstructionsResult,
            parametersResult);
    }

    public override async Task<IDisplayResult> UpdateAsync(AIProfile profile, UpdateEditorContext context)
    {
        var mainFieldsModel = new EditProfileMainFieldsViewModel();

        var model = new EditProfileViewModel();

        var connectionModel = new EditConnectionProfileViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);
        await context.Updater.TryUpdateModelAsync(mainFieldsModel, Prefix);
        await context.Updater.TryUpdateModelAsync(connectionModel, Prefix);

        if (context.IsNew)
        {
            // Set the name only during profile creation. Editing the name afterward is not allowed.
            var name = mainFieldsModel.Name?.Trim();

            if (string.IsNullOrEmpty(name))
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(mainFieldsModel.Name), S["Technical name is required."]);
            }
            else if (await _profileStore.FindByNameAsync(name) is not null)
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(mainFieldsModel.Name), S["A profile with this name already exists. The name must be unique."]);
            }

            profile.Name = name;
        }

        if (string.IsNullOrEmpty(mainFieldsModel.DisplayText))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(mainFieldsModel.DisplayText), S["Title is required."]);
        }

        if (model.ProfileType == AIProfileType.TemplatePrompt)
        {
            if (string.IsNullOrEmpty(model.PromptTemplate))
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(model.PromptTemplate), S["Prompt template is required."]);
            }
            else if (!RestrictedLiquid.TryValidate(model.PromptTemplate, out var promptTemplateError))
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(model.PromptTemplate), S["The prompt template isn't valid Liquid: {0}", promptTemplateError]);
            }
        }

        if (model.ProfileType == AIProfileType.Agent)
        {
            if (string.IsNullOrEmpty(model.Description?.Trim()))
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(model.Description), S["Description is required for agent profiles."]);
            }

            var agentMetadata = profile.GetOrCreate<AgentMetadata>();
            agentMetadata.Availability = model.AgentAvailability;
            agentMetadata.AllowToolInvocation = model.AgentAllowToolInvocation;
            profile.Put(agentMetadata);
        }

        profile.DisplayText = mainFieldsModel.DisplayText;
        profile.PromptSubject = model.PromptSubject?.Trim();
        profile.PromptTemplate = model.PromptTemplate;
        profile.WelcomeMessage = model.WelcomeMessage;
        profile.Description = model.Description?.Trim();
        profile.TitleType = model.TitleType;
        profile.Type = model.ProfileType;
        profile.OrchestratorName = connectionModel.OrchestratorName;

        var parametersModel = new ProfileMetadataViewModel();

        await context.Updater.TryUpdateModelAsync(parametersModel, Prefix);

        var metadata = profile.GetOrCreate<AIProfileMetadata>();
        metadata.InitialPrompt = model.AddInitialPrompt ? model.InitialPrompt?.Trim() : null;

        metadata.FrequencyPenalty = parametersModel.FrequencyPenalty;

        if (model.ProfileType == AIProfileType.Chat && model.AddInitialPrompt && string.IsNullOrWhiteSpace(metadata.InitialPrompt))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.InitialPrompt), S["An opening message is required when 'Start the conversation automatically' is enabled."]);
        }
        else if (!RestrictedLiquid.TryValidate(metadata.InitialPrompt, out var initialPromptError))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.InitialPrompt), S["The opening message isn't valid Liquid: {0}", initialPromptError]);
        }

        if (model.ProfileType == AIProfileType.Chat)
        {
            if (!parametersModel.PastMessagesCount.HasValue)
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(parametersModel.PastMessagesCount), S["Past messages count is required."]);
            }
            else if (parametersModel.PastMessagesCount.Value < 1)
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(parametersModel.PastMessagesCount), S["Past messages count cannot be less than {0}.", 1]);
            }
            else
            {
                metadata.PastMessagesCount = parametersModel.PastMessagesCount.Value;
            }
        }

        metadata.PresencePenalty = parametersModel.PresencePenalty;
        metadata.Temperature = parametersModel.Temperature;
        metadata.MaxTokens = parametersModel.MaxTokens;
        metadata.TopP = parametersModel.TopP;

        if (_defaultAIOptions.EnableDistributedCaching)
        {
            metadata.UseCaching = parametersModel.UseCaching;
        }

        var settings = profile.GetSettings<AIProfileSettings>();

        if (!settings.LockSystemMessage)
        {
            metadata.SystemMessage = parametersModel.SystemMessage;

            if (!RestrictedLiquid.TryValidate(metadata.SystemMessage, out var instructionsError))
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(parametersModel.SystemMessage), S["The instructions aren't valid Liquid: {0}", instructionsError]);
            }
        }

        profile.Put(metadata);

        return Edit(profile, context);
    }
}
