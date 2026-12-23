using CrestApps.Core;
using CrestApps.Core.AI.Copilot.Models;
using CrestApps.Core.AI.Copilot.Services;
using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.AI.Chat.Copilot.Services;
using CrestApps.OrchardCore.AI.Chat.Copilot.Settings;
using CrestApps.OrchardCore.AI.Chat.Copilot.ViewModels;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Settings;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.AI.Chat.Copilot.Drivers;

internal sealed class ChatInteractionCopilotDisplayDriver : DisplayDriver<ChatInteraction>
{
    private readonly GitHubOAuthService _oauthService;
    private readonly UserManager<IUser> _userManager;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly ISiteService _siteService;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ChatInteractionCopilotDisplayDriver"/> class.
    /// </summary>
    /// <param name="oauthService">The oauth service.</param>
    /// <param name="userManager">The user manager.</param>
    /// <param name="httpContextAccessor">The http context accessor.</param>
    /// <param name="siteService">The site service.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ChatInteractionCopilotDisplayDriver(
        GitHubOAuthService oauthService,
        UserManager<IUser> userManager,
        IHttpContextAccessor httpContextAccessor,
        ISiteService siteService,
        IStringLocalizer<ChatInteractionCopilotDisplayDriver> stringLocalizer)
    {
        _oauthService = oauthService;
        _userManager = userManager;
        _httpContextAccessor = httpContextAccessor;
        _siteService = siteService;
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(ChatInteraction interaction, BuildEditorContext context)
    {
        return Initialize<EditCopilotProfileViewModel>("ChatInteractionCopilotConfig_Edit", async model =>
        {
            var copilotSettings = interaction.GetOrCreate<CopilotSessionMetadata>();

            model.CopilotModel = copilotSettings.CopilotModel;
            model.IsAllowAll = copilotSettings.IsAllowAll;
            model.CopilotReasoningEffort = copilotSettings.ReasoningEffort;

            // Load site-level settings to determine auth mode.
            var siteSettings = await _siteService.GetSettingsAsync<CopilotSettings>();
            model.AuthenticationType = siteSettings.AuthenticationType;
            model.IsCopilotConfigured = siteSettings.IsConfigured(await _siteService.GetSettingsAsync<CopilotSecretSettings>());

            if (!model.IsCopilotConfigured)
            {
                model.AvailableModels = [];

                return;
            }

            if (siteSettings.AuthenticationType == CopilotAuthenticationType.ApiKey)
            {
                // BYOK mode — no GitHub auth needed.
                model.AvailableModels = [];
            }
            else if (siteSettings.AuthenticationType == CopilotAuthenticationType.GitHubOAuth)
            {
                // GitHub OAuth mode — only fetch auth/models when the orchestrator is Copilot.

                if (string.Equals(interaction.OrchestratorName, CopilotOrchestrator.OrchestratorName, StringComparison.OrdinalIgnoreCase) &&
                    _httpContextAccessor.HttpContext?.User is not null)
                {
                    var user = await _userManager.GetUserAsync(_httpContextAccessor.HttpContext.User);

                    if (user is not null)
                    {
                        var userId = await _userManager.GetUserIdAsync(user);
                        model.IsAuthenticated = await _oauthService.IsAuthenticatedAsync(userId);

                        if (model.IsAuthenticated)
                        {
                            var credential = await _oauthService.GetCredentialAsync(userId);
                            model.GitHubUsername = credential?.GitHubUsername;

                            var models = await _oauthService.ListModelsAsync(userId);

                            if (models.Count > 0)
                            {
                                model.AvailableModels = models
                                    .Select(m => new SelectListItem(CopilotModelDisplayTextFormatter.Format(m), m.Id))
                                    .ToList();
                            }
                        }
                    }
                }

                model.AvailableModels ??= [];
            }
            else
            {
                model.AvailableModels = [];
            }
        }).Location(l => l.Zone("Parameters", "4").Tab(CommonLocalizationSources.Settings, "1").Card(CommonLocalizationSources.General, "1"));
    }
}
