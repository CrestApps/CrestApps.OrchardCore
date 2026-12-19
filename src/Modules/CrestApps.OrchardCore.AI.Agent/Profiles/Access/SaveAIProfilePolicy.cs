using CrestApps.Core.AI.Extensions;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Core.ServiceIdentity;
using CrestApps.OrchardCore.AI.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CrestApps.OrchardCore.AI.Agent.Profiles.Access;

/// <summary>
/// The access rule of saveAIProfile. Only a profile made from a profile template gets tools, tool instances and agents
/// (the template's), so the caller may make it only when they may pick each of those.
/// </summary>
internal sealed class SaveAIProfilePolicy : AIProfileCapabilityChangePolicy
{
    private readonly IServiceProvider _serviceProvider;

    /// <summary>
    /// Initializes a new instance of the <see cref="SaveAIProfilePolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="profileManager">The AI profile manager.</param>
    /// <param name="toolInstanceAccessor">The tool instances.</param>
    /// <param name="toolAccessEvaluator">Decides who may pick a tool.</param>
    /// <param name="toolDefinitions">The registered tools.</param>
    /// <param name="serviceProvider">The services, for the profile templates.</param>
    public SaveAIProfilePolicy(
        IAuthorizationService authorizationService,
        IAIProfileManager profileManager,
        IAIToolInstanceAccessor toolInstanceAccessor,
        IAIToolAccessEvaluator toolAccessEvaluator,
        IOptions<AIToolDefinitionOptions> toolDefinitions,
        IServiceProvider serviceProvider)
        : base(authorizationService, profileManager, toolInstanceAccessor, toolAccessEvaluator, toolDefinitions)
    {
        _serviceProvider = serviceProvider;
    }

    /// <inheritdoc/>
    protected override async Task<(AIProfile Before, AIProfile After)> GetChangeAsync(AIToolAccessContext context, CancellationToken cancellationToken)
    {
        if (!context.Arguments.TryGetFirstString("templateId", out var templateId) || string.IsNullOrWhiteSpace(templateId))
        {
            return (null, null);
        }

        var templateManager = _serviceProvider.GetService<IAIProfileTemplateManager>();
        var factory = _serviceProvider.GetService<AIProfileTemplateProfileFactory>();
        var template = templateManager is null ? null : await templateManager.FindByIdAsync(templateId.Trim(), cancellationToken);

        if (template is null || factory is null)
        {
            return (null, null);
        }

        var profile = await factory.NewFromTemplateAsync(template);

        if (profile is not null)
        {
            await AIServiceIdentityTemplates.KeepOnlyChoosableRoleAsync(_serviceProvider, profile, context.User);
        }

        return (null, profile);
    }
}
