using CrestApps.Core;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Core.Services;

/// <summary>
/// Builds a profile from a template on the server and persists it, without a round trip through the profile
/// editor.
/// </summary>
/// <remarks>
/// The editor rebuilds a new profile from the fields it renders, so a template value with no field of its own
/// never reaches a profile saved there. Building the profile here keeps every value the template carries.
/// </remarks>
public sealed class AIProfileTemplateProfileFactory
{
    private readonly IAIProfileManager _profileManager;
    private readonly IEnumerable<IAIProfileTemplateApplicationHandler> _handlers;
    private readonly DefaultAIOptions _defaultAIOptions;
    private readonly AIToolDefinitionOptions _toolDefinitions;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIProfileTemplateProfileFactory"/> class.
    /// </summary>
    /// <param name="profileManager">The AI profile manager.</param>
    /// <param name="handlers">The handlers that finish a profile built from a template before it is persisted.</param>
    /// <param name="defaultAIOptions">The default AI options that fill parameters the template leaves empty.</param>
    /// <param name="toolDefinitions">The registered tools, to leave out the ones the site doesn't have.</param>
    /// <param name="logger">The logger.</param>
    public AIProfileTemplateProfileFactory(
        IAIProfileManager profileManager,
        IEnumerable<IAIProfileTemplateApplicationHandler> handlers,
        IOptions<DefaultAIOptions> defaultAIOptions,
        IOptions<AIToolDefinitionOptions> toolDefinitions,
        ILogger<AIProfileTemplateProfileFactory> logger)
    {
        _profileManager = profileManager;
        _handlers = handlers;
        _defaultAIOptions = defaultAIOptions.Value;
        _toolDefinitions = toolDefinitions.Value;
        _logger = logger;
    }

    /// <summary>
    /// Creates a new, unsaved profile with its identifier assigned and the template's values applied.
    /// </summary>
    /// <param name="template">The template to build the profile from.</param>
    /// <returns>The new profile, or <see langword="null"/> when the profile manager could not create one.</returns>
    /// <remarks>
    /// Nothing is persisted and no <see cref="IAIProfileTemplateApplicationHandler"/> runs yet, so a profile
    /// that fails validation afterwards leaves nothing behind. Call <see cref="CreateAsync"/> to persist it.
    /// </remarks>
    public async Task<AIProfile> NewFromTemplateAsync(AIProfileTemplate template)
    {
        ArgumentNullException.ThrowIfNull(template);

        var profile = await _profileManager.NewAsync();

        if (profile is null)
        {
            return null;
        }

        await ApplyAsync(profile, template);

        PopulateDefaultParameters(profile);

        return profile;
    }

    /// <summary>
    /// Copies the values of a template onto a profile, without the tools and agents this site doesn't have, such as the
    /// ones of a feature that is off.
    /// </summary>
    /// <param name="profile">The profile to fill: a new one, or a copy of a stored one.</param>
    /// <param name="template">The template to copy from.</param>
    /// <returns>A task.</returns>
    /// <remarks>
    /// Nobody can be given access to a tool or agent the site doesn't have, so nobody could create the profile with it;
    /// and a name kept in the profile would become a tool nobody picked once its feature is turned on. A name the profile
    /// had before stays, because the template didn't add it.
    /// </remarks>
    public async Task ApplyAsync(AIProfile profile, AIProfileTemplate template)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(template);

        var toolsBefore = GetToolNames(profile);
        var agentsBefore = GetAgentNames(profile);

        AIProfileTemplateApplicator.Apply(profile, template);

        await RemoveUnavailableAsync(profile, template, toolsBefore, agentsBefore);
    }

    /// <summary>
    /// Lets every <see cref="IAIProfileTemplateApplicationHandler"/> finish the profile, then persists it.
    /// </summary>
    /// <param name="profile">A profile returned by <see cref="NewFromTemplateAsync"/> that passed validation.</param>
    /// <param name="template">The template the profile was built from.</param>
    public async Task CreateAsync(AIProfile profile, AIProfileTemplate template)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(template);

        var context = new AIProfileTemplateAppliedContext(profile, template);

        await _handlers.InvokeAsync((handler, ctx) => handler.AppliedAsync(ctx), context, _logger);

        await _profileManager.CreateAsync(profile);
    }

    /// <summary>
    /// Gets the tools and agents a template names that a profile built from it doesn't have, because this site doesn't
    /// have them now. The ones that join it later are in its <see cref="LaterAgentsMetadata"/>.
    /// </summary>
    /// <param name="profile">A profile returned by <see cref="NewFromTemplateAsync"/> or filled by <see cref="ApplyAsync"/>.</param>
    /// <param name="template">The template the profile was built from.</param>
    /// <returns>The names, in order.</returns>
    public static string[] GetLeftOut(AIProfile profile, AIProfileTemplate template)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(template);

        var metadata = template.GetOrCreate<ProfileTemplateMetadata>();

        return [.. (metadata.ToolNames ?? []).Except(GetToolNames(profile), StringComparer.OrdinalIgnoreCase)
            .Concat((metadata.AgentNames ?? []).Except(GetAgentNames(profile), StringComparer.OrdinalIgnoreCase))
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Order(StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>
    /// Leaves out the tools and agents a template added and this site doesn't have. The agents the template announces for
    /// later are kept apart until <see cref="LaterAgentsFeatureHandler"/> adds them.
    /// </summary>
    private async Task RemoveUnavailableAsync(AIProfile profile, AIProfileTemplate template, string[] toolsBefore, string[] agentsBefore)
    {
        if (profile.TryGet<FunctionInvocationMetadata>(out var tools) && tools.Names is { Length: > 0 })
        {
            tools.Names = [.. tools.Names.Where(name => IsKept(name, toolsBefore) || (!string.IsNullOrEmpty(name) && _toolDefinitions.TryGetTool(_toolDefinitions.ResolveToolName(name), out _)))];
            profile.Put(tools);
        }

        var laterNames = template.TryGet<ProfileScenarioMetadata>(out var scenario)
            ? (scenario.LaterAgentNames ?? []).Where(name => !string.IsNullOrWhiteSpace(name)).ToArray()
            : [];
        var agents = profile.GetOrCreate<AgentInvocationMetadata>();

        if (agents.Names is { Length: > 0 } || laterNames.Length > 0)
        {
            var known = (await _profileManager.GetAsync(AIProfileType.Agent) ?? []).Select(agent => agent.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);

            agents.Names = [.. (agents.Names ?? []).Union(laterNames, StringComparer.OrdinalIgnoreCase).Where(name => IsKept(name, agentsBefore) || (!string.IsNullOrEmpty(name) && known.Contains(name)))];
            profile.Put(agents);

            if (laterNames.Where(name => !known.Contains(name)).ToArray() is { Length: > 0 } waiting)
            {
                profile.Put(new LaterAgentsMetadata { Names = waiting });
            }
        }
    }

    private static bool IsKept(string name, string[] before)
        => before.Contains(name, StringComparer.OrdinalIgnoreCase);

    private static string[] GetToolNames(AIProfile profile)
        => profile.TryGet<FunctionInvocationMetadata>(out var tools) ? tools.Names ?? [] : [];

    private static string[] GetAgentNames(AIProfile profile)
        => profile.TryGet<AgentInvocationMetadata>(out var agents) ? agents.Names ?? [] : [];

    /// <summary>
    /// Fills the model parameters the template leaves empty with the configured defaults.
    /// </summary>
    /// <remarks>
    /// The editor shows these defaults in its fields and saves whatever the fields hold, so this produces the
    /// profile that saving the prefilled editor would have. The past messages count is kept only for a chat
    /// profile, because that is the only type the editor saves it for, and a chat profile cannot be saved
    /// without one.
    /// </remarks>
    private void PopulateDefaultParameters(AIProfile profile)
    {
        var metadata = profile.GetOrCreate<AIProfileMetadata>();

        metadata.FrequencyPenalty ??= _defaultAIOptions.FrequencyPenalty;
        metadata.PresencePenalty ??= _defaultAIOptions.PresencePenalty;
        metadata.Temperature ??= _defaultAIOptions.Temperature;
        metadata.MaxTokens ??= _defaultAIOptions.MaxOutputTokens;
        metadata.TopP ??= _defaultAIOptions.TopP;

        if (profile.Type == AIProfileType.Chat)
        {
            metadata.PastMessagesCount ??= _defaultAIOptions.PastMessagesCount;
        }

        profile.Put(metadata);
    }
}
