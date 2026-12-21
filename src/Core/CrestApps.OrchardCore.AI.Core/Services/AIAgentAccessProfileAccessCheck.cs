using CrestApps.Core;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core.ViewModels;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.AI.Core.Services;

/// <summary>
/// Applies the rules of an agent's "Who may use it" editor to every other way an agent profile is saved: the AI profiles
/// API, a restored version and the AI tools that save or restore a profile. Letting more callers in needs
/// <c>Access any AI agent</c>, a newly chosen permission must be one the caller holds and visitors don't, and anyone is
/// allowed only where the editor allows it. A rule left as saved passes.
/// </summary>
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

        if (context.Changed.Type != AIProfileType.Agent)
        {
            return;
        }

        // A profile that was not an agent had no rule in effect, so it is compared with the default: its own permission.
        var stored = context.Current?.Type == AIProfileType.Agent && context.Current.TryGet<AIAgentAccessMetadata>(out var saved)
            ? saved
            : new AIAgentAccessMetadata();

        var posted = context.Changed.TryGet<AIAgentAccessMetadata>(out var changed)
            ? changed
            : new AIAgentAccessMetadata();

        var resource = new AIToolAccessResource(AIToolAccessResourceType.AgentProfile, context.Changed.ItemId, context.Changed.Name);
        var model = new AIToolAccessRuleViewModel
        {
            Callers = posted.Callers,
            Permissions = [.. posted.GetPermissionNames() ?? []],
        };

        var modelState = new ModelStateDictionary();

        await _ruleEditor.ValidateLooseningAsync(
            AIToolAccessResourceType.AgentProfile,
            new AIToolAccessLevel(stored.Callers, AIToolKind.Unspecified, false, AIToolAccessRuleEditor.GetCallerPermissions(stored, resource)),
            new AIToolAccessLevel(model.Callers, AIToolKind.Unspecified, false, AIToolAccessRuleEditor.GetCallerPermissions(model, resource)),
            modelState,
            string.Empty,
            context.User);

        await _ruleEditor.ValidateAsync(model, stored, AIToolAccessRuleEditor.IsAnyoneAllowed(AIToolKind.External), modelState, string.Empty, context.User);

        if (!modelState.IsValid)
        {
            context.Errors[ErrorKey] = [.. modelState.Values
                .SelectMany(entry => entry.Errors)
                .Select(error => error.ErrorMessage)
                .Distinct(StringComparer.Ordinal)];
        }
    }
}
