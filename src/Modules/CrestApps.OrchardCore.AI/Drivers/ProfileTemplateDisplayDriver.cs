using CrestApps.Core;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Orchestration;
using CrestApps.Core.AI.ResponseHandling;
using CrestApps.OrchardCore.AI.Core.ViewModels;
using CrestApps.OrchardCore.AI.ViewModels;
using CrestApps.OrchardCore.Core.Liquid;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.AI.Drivers;

/// <summary>
/// Display driver for Profile-source templates.
/// Manages orchestration, profile-specific fields, and model parameters
/// stored in <see cref="ProfileTemplateMetadata"/>.
/// </summary>
internal sealed class ProfileTemplateDisplayDriver : DisplayDriver<AIProfileTemplate>
{
    private static readonly LocalizationSource _instructionsSource = LocalizationSource.Create<ProfileTemplateDisplayDriver>("Instructions");
    private static readonly LocalizationSource _parametersSource = LocalizationSource.Create<ProfileTemplateDisplayDriver>("Parameters");

    private readonly OrchestratorOptions _orchestratorOptions;
    private readonly IChatResponseHandlerResolver _handlerResolver;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProfileTemplateDisplayDriver"/> class.
    /// </summary>
    /// <param name="orchestratorOptions">The orchestrator options containing available orchestrator descriptors.</param>
    /// <param name="handlerResolver">The resolver used to retrieve registered chat response handlers.</param>
    /// <param name="stringLocalizer">The string localizer for this driver.</param>
    public ProfileTemplateDisplayDriver(
        IOptions<OrchestratorOptions> orchestratorOptions,
        IChatResponseHandlerResolver handlerResolver,
        IStringLocalizer<ProfileTemplateDisplayDriver> stringLocalizer)
    {
        _orchestratorOptions = orchestratorOptions.Value;
        _handlerResolver = handlerResolver;
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(AIProfileTemplate template, BuildEditorContext context)
    {
        if (template.Source != AITemplateSources.Profile)
        {
            return null;
        }

        var metadata = template.GetOrCreate<ProfileTemplateMetadata>();

        var connectionResult = Initialize<AIProfileTemplateConnectionViewModel>("AIProfileTemplateConnection_Edit", model =>
        {
            model.OrchestratorName = metadata.OrchestratorName;

            model.Orchestrators = _orchestratorOptions.GetOrchestratorDescriptors()
            .Select(x => new SelectListItem(x.Value.Title ?? x.Key, x.Key))
            .ToList();
        }).Location(l => l.Zone("Content", "2").Card(CommonLocalizationSources.General, "1"));

        var generalFieldsResult = Initialize<AIProfileTemplateProfileFieldsViewModel>("AIProfileTemplateGeneralFields_Edit", model =>
        {
            PopulateProfileFields(metadata, model);
        }).Location(l => l.Zone("Content", "5").Card(CommonLocalizationSources.General, "1"));

        var interactionFieldsResult = Initialize<AIProfileTemplateProfileFieldsViewModel>("AIProfileTemplateInteractionFields_Edit", model =>
        {
            PopulateProfileFields(metadata, model);
        }).Location(l => l.Zone("Content", "6").Card(CommonLocalizationSources.General, "1"));

        var instructionFieldsResult = Initialize<AIProfileTemplateProfileFieldsViewModel>("AIProfileTemplateInstructionFields_Edit", model =>
        {
            PopulateProfileFields(metadata, model);
        }).Location(l => l.Zone("Content", "1").Card(_instructionsSource, "4"));

        var systemInstructionsResult = Initialize<AIProfileTemplateParametersViewModel>("AIProfileTemplateSystemInstructions_Edit", model =>
        {
            PopulateParameters(metadata, model);
        }).Location(l => l.Zone("Content", "5").Card(_instructionsSource, "4"));

        var parametersResult = Initialize<AIProfileTemplateParametersViewModel>("AIProfileTemplateParameters_Edit", model =>
        {
            PopulateParameters(metadata, model);
        }).Location(l => l.Zone("Content", "1").Card(_parametersSource, "5"));

        var results = new List<IDisplayResult>
        {
            connectionResult,
            generalFieldsResult,
            interactionFieldsResult,
            instructionFieldsResult,
            systemInstructionsResult,
            parametersResult,
        };

        var responseHandlerResult = GetResponseHandlerResult(template, metadata);

        if (responseHandlerResult != null)
        {
            results.Add(responseHandlerResult);
        }

        return Combine(results.ToArray());
    }

    public override async Task<IDisplayResult> UpdateAsync(AIProfileTemplate template, UpdateEditorContext context)
    {
        if (template.Source != AITemplateSources.Profile)
        {
            return null;
        }

        var metadata = template.GetOrCreate<ProfileTemplateMetadata>();

        var connectionModel = new AIProfileTemplateConnectionViewModel();
        await context.Updater.TryUpdateModelAsync(connectionModel, Prefix);

        metadata.OrchestratorName = connectionModel.OrchestratorName;
        metadata.InitialResponseHandlerName = connectionModel.InitialResponseHandlerName?.Trim();

        var profileFieldsModel = new AIProfileTemplateProfileFieldsViewModel();
        await context.Updater.TryUpdateModelAsync(profileFieldsModel, Prefix);

        if (!profileFieldsModel.ProfileType.HasValue)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(profileFieldsModel.ProfileType), S["Profile type is required."]);
        }

        metadata.WelcomeMessage = profileFieldsModel.WelcomeMessage;
        metadata.PromptTemplate = profileFieldsModel.PromptTemplate;
        metadata.PromptSubject = profileFieldsModel.PromptSubject;
        metadata.ProfileType = profileFieldsModel.ProfileType;

        // Only an agent has a description of its own. Any other profile, and an agent left without one, takes the
        // template's, which AIProfileTemplateDisplayDriver has already read.
        metadata.Description = profileFieldsModel.ProfileType == AIProfileType.Agent && !string.IsNullOrWhiteSpace(profileFieldsModel.AgentDescription)
            ? profileFieldsModel.AgentDescription.Trim()
            : template.Description?.Trim();

        metadata.AgentAvailability = profileFieldsModel.AgentAvailability;

        // Only an agent reads this, so the template keeps no opinion on it for any other profile type.
        metadata.AllowToolInvocation = profileFieldsModel.ProfileType == AIProfileType.Agent && profileFieldsModel.AllowToolInvocation
            ? true
            : null;
        metadata.TitleType = profileFieldsModel.TitleType;

        var parametersModel = new AIProfileTemplateParametersViewModel();
        await context.Updater.TryUpdateModelAsync(parametersModel, Prefix);

        metadata.SystemMessage = parametersModel.SystemMessage;

        // The profiles made from the template take its instructions, and could not be saved with them.
        if (!RestrictedLiquid.TryValidate(metadata.SystemMessage, out var instructionsError))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(parametersModel.SystemMessage), S["The instructions aren't valid Liquid: {0}", instructionsError]);
        }

        metadata.Temperature = parametersModel.Temperature;
        metadata.TopP = parametersModel.TopP;
        metadata.FrequencyPenalty = parametersModel.FrequencyPenalty;
        metadata.PresencePenalty = parametersModel.PresencePenalty;
        metadata.MaxOutputTokens = parametersModel.MaxOutputTokens;
        metadata.PastMessagesCount = parametersModel.PastMessagesCount;

        template.Put(metadata);

        return Edit(template, context);
    }

    private void PopulateProfileFields(ProfileTemplateMetadata metadata, AIProfileTemplateProfileFieldsViewModel model)
    {
        model.WelcomeMessage = metadata.WelcomeMessage;
        model.PromptTemplate = metadata.PromptTemplate;
        model.PromptSubject = metadata.PromptSubject;
        model.AgentDescription = metadata.Description;
        model.ProfileType = metadata.ProfileType;
        model.AgentAvailability = metadata.AgentAvailability;
        model.AllowToolInvocation = metadata.AllowToolInvocation ?? false;
        model.TitleType = metadata.TitleType;

        model.ProfileTypes =
        [
            new SelectListItem(S["Chat"], nameof(AIProfileType.Chat)),
            new SelectListItem(S["Utility"], nameof(AIProfileType.Utility)),
            new SelectListItem(S["Template generated prompt"], nameof(AIProfileType.TemplatePrompt)),
            new SelectListItem(S["Agent"], nameof(AIProfileType.Agent)),
        ];

        model.TitleTypes =
        [
            new SelectListItem(S["Set the first prompt as the title"], nameof(AISessionTitleType.InitialPrompt)),
            new SelectListItem(S["Generate a title based on the first prompt"], nameof(AISessionTitleType.Generated)),
        ];

        model.AvailabilityTypes =
        [
            new SelectListItem(S["On demand"], nameof(AgentAvailability.OnDemand)),
            new SelectListItem(S["Always available"], nameof(AgentAvailability.AlwaysAvailable)),
        ];
    }

    private static void PopulateParameters(ProfileTemplateMetadata metadata, AIProfileTemplateParametersViewModel model)
    {
        model.SystemMessage = metadata.SystemMessage;
        model.Temperature = metadata.Temperature;
        model.TopP = metadata.TopP;
        model.FrequencyPenalty = metadata.FrequencyPenalty;
        model.PresencePenalty = metadata.PresencePenalty;
        model.MaxOutputTokens = metadata.MaxOutputTokens;
        model.PastMessagesCount = metadata.PastMessagesCount;
    }

    private ShapeResult GetResponseHandlerResult(AIProfileTemplate template, ProfileTemplateMetadata metadata)
    {
        if (template.Source != AITemplateSources.Profile)
        {
            return null;
        }

        var handlers = _handlerResolver.GetAll().ToList();

        if (handlers.Count <= 1)
        {
            return null;
        }

        return Initialize<AIProfileTemplateConnectionViewModel>("AIProfileTemplateResponseHandler_Edit", model =>
        {
            model.InitialResponseHandlerName = metadata.InitialResponseHandlerName;
            model.ResponseHandlers = handlers
            .Select(h => new SelectListItem(h.Name, h.Name))
            .OrderBy(x => x.Text)
            .ToList();
        }).Location(l => l.Zone("Content", "9").Card(CommonLocalizationSources.General, "1"));
    }
}
