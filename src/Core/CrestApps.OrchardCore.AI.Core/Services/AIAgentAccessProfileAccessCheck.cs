using CrestApps.Core;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core.Extensions;
using CrestApps.OrchardCore.AI.Core.ViewModels;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.AI.Core.Services;

/// <summary>
/// Applies the rules of an agent's "Who may use it" editor to every other way an agent profile is saved: the AI profiles
/// API, a restored version and the AI tools that save or restore a profile. Letting more callers in needs
/// <c>Access any AI agent</c>, a newly chosen permission must be one the caller holds and visitors don't, and anyone is
/// allowed only where the editor allows it. A rule left as saved passes.
/// </summary>
/// <remarks>
/// A rule on a profile that is not an agent has no effect, but it is checked too: the profile may be turned into an agent
/// later, and saving the profile as another type first must not be a way to loosen the rule. A profile without a rule that
/// is not an agent is not checked.
/// </remarks>
public sealed class AIAgentAccessProfileAccessCheck : IAIProfileCapabilityAccessCheck
{
    /// <summary>
    /// The key of the error.
    /// </summary>
    public const string ErrorKey = "agentAccess";

    private readonly AIToolAccessRuleEditor _ruleEditor;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIAgentAccessProfileAccessCheck"/> class.
    /// </summary>
    /// <param name="ruleEditor">The rule editor, whose checks this applies.</param>
    public AIAgentAccessProfileAccessCheck(AIToolAccessRuleEditor ruleEditor)
    {
        _ruleEditor = ruleEditor;
    }

    /// <inheritdoc/>
    public async ValueTask CheckAsync(AIProfileCapabilityAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (!context.Changed.CanRead<AIAgentAccessMetadata>())
        {
            context.Errors[ErrorKey] = ["Who may use the agent can't be read. Check the names of the callers."];

            return;
        }

        AIAgentAccessMetadata saved = null;
        AIAgentAccessMetadata changed = null;

        // A saved rule that can't be read counts as none, which is the closed one.
        var hasSaved = context.Current?.CanRead<AIAgentAccessMetadata>() == true && context.Current.TryGet(out saved);
        var hasChanged = context.Changed.TryGet(out changed);
        var isAgent = context.Changed.Type == AIProfileType.Agent;

        if (!isAgent && !hasSaved && !hasChanged)
        {
            return;
        }

        var posted = changed ?? new AIAgentAccessMetadata();

        // The rules the changed one may not be looser than. A profile that was not an agent had no rule in effect, so one
        // that becomes an agent is compared with the default (its own permission) too, not only with a rule saved on it
        // before such rules were checked.
        List<AIAgentAccessMetadata> baselines = [saved ?? new AIAgentAccessMetadata()];

        if (isAgent && hasSaved && context.Current.Type != AIProfileType.Agent)
        {
            baselines.Add(new AIAgentAccessMetadata());
        }

        var resource = new AIToolAccessResource(AIToolAccessResourceType.AgentProfile, context.Changed.ItemId, context.Changed.Name);
        var model = new AIToolAccessRuleViewModel
        {
            Callers = posted.Callers,
            Permissions = [.. posted.GetPermissionNames() ?? []],
        };

        var modelState = new ModelStateDictionary();

        foreach (var stored in baselines)
        {
            await _ruleEditor.ValidateLooseningAsync(
                AIToolAccessResourceType.AgentProfile,
                new AIToolAccessLevel(stored.Callers, AIToolKind.Unspecified, false, AIToolAccessRuleEditor.GetCallerPermissions(stored, resource)),
                new AIToolAccessLevel(model.Callers, AIToolKind.Unspecified, false, AIToolAccessRuleEditor.GetCallerPermissions(model, resource)),
                modelState,
                string.Empty,
                context.User);

            await _ruleEditor.ValidateAsync(model, stored, AIToolAccessRuleEditor.IsAnyoneAllowed(AIToolKind.External), modelState, string.Empty, context.User);
        }

        if (!modelState.IsValid)
        {
            context.Errors[ErrorKey] = [.. modelState.Values
                .SelectMany(entry => entry.Errors)
                .Select(error => error.ErrorMessage)
                .Distinct(StringComparer.Ordinal)];
        }
    }
}
