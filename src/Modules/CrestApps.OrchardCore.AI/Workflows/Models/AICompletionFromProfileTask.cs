using CrestApps.Core.AI.Completions;
using CrestApps.Core.AI.Deployments;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Orchestration;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Conversations;
using CrestApps.OrchardCore.AI.Core.Extensions;
using CrestApps.OrchardCore.AI.Core.ServiceIdentity;
using Fluid;
using Fluid.Values;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Liquid;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;

namespace CrestApps.OrchardCore.AI.Workflows.Models;

/// <summary>
/// A workflow task activity that performs AI completion using an AI profile.
/// </summary>
public sealed class AICompletionFromProfileTask : TaskActivity<AICompletionFromProfileTask>
{
    private readonly INamedCatalogManager<AIProfile> _profileManager;
    private readonly IAICompletionService _completionService;
    private readonly IAIDeploymentManager _deploymentManager;
    private readonly ILiquidTemplateManager _liquidTemplateManager;
    private readonly IAICompletionContextBuilder _completionContextBuilder;
    private readonly IToolRegistry _toolRegistry;
    private readonly IServiceProvider _serviceProvider;

    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AICompletionFromProfileTask"/> class.
    /// </summary>
    /// <param name="profileManager">The profile manager for resolving AI profiles.</param>
    /// <param name="completionService">The AI completion service.</param>
    /// <param name="deploymentManager">The deployment manager for resolving deployments.</param>
    /// <param name="liquidTemplateManager">The Liquid template manager for rendering prompt templates.</param>
    /// <param name="completionContextBuilder">The completion context builder.</param>
    /// <param name="toolRegistry">The tool registry, which offers the profile's tools the caller may use.</param>
    /// <param name="serviceProvider">The services, which resolve who the AI tools run as.</param>
    /// <param name="logger">The logger instance.</param>
    /// <param name="stringLocalizer">The string localizer for this task.</param>
    public AICompletionFromProfileTask(
        INamedCatalogManager<AIProfile> profileManager,
        IAICompletionService completionService,
        IAIDeploymentManager deploymentManager,
        ILiquidTemplateManager liquidTemplateManager,
        IAICompletionContextBuilder completionContextBuilder,
        IToolRegistry toolRegistry,
        IServiceProvider serviceProvider,
        ILogger<AICompletionFromProfileTask> logger,
        IStringLocalizer<AICompletionFromProfileTask> stringLocalizer)
    {
        _profileManager = profileManager;
        _completionService = completionService;
        _deploymentManager = deploymentManager;
        _liquidTemplateManager = liquidTemplateManager;
        _completionContextBuilder = completionContextBuilder;
        _toolRegistry = toolRegistry;
        _serviceProvider = serviceProvider;
        _logger = logger;
        S = stringLocalizer;
    }

    public override LocalizedString DisplayText => S["AI Completion using Profile"];

    public override LocalizedString Category => S["Artificial intelligence"];

    /// <summary>
    /// Gets or sets the AI profile identifier to use for the completion.
    /// </summary>
    public string ProfileId
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>
    /// Gets or sets the Liquid prompt template used to generate the user prompt.
    /// </summary>
    public string PromptTemplate
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>
    /// Gets or sets the property name used to store the AI response in the workflow output.
    /// </summary>
    public string ResultPropertyName
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>
    /// Gets or sets the role the AI tools of the task run as, or <see langword="null"/> for a visitor, the default.
    /// </summary>
    public string RunToolsAsRoleName
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        // Saved workflows store these names in their transitions, and Orchard Core matches them case-sensitively, so a
        // casing sweep must not change them: they are the exception to sentence case.
        return Outcome(S["Done"], S["Drew Blank"], S["Failed"]);
    }

    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        var profile = await _profileManager.FindByIdAsync(ProfileId);

        if (profile is null)
        {
            return Outcome("Failed");
        }

        var userPrompt = await _liquidTemplateManager.RenderStringAsync(PromptTemplate, NullEncoder.Default,
        new Dictionary<string, FluidValue>()
        {
            ["Profile"] = ObjectValue.Create(profile),
        });

        if (string.IsNullOrWhiteSpace(userPrompt))
        {
            _logger.LogWarning("The generated prompt from the template is empty.");

            return Outcome("Failed");
        }

        try
        {
            // The tools run as the role the task names, or as a visitor: never as whoever triggered the workflow.
            var principal = await AIServiceIdentityWorkflows.ResolveAsync(_serviceProvider, workflowContext, RunToolsAsRoleName, profile.ItemId);
            using var identityScope = _serviceProvider.BeginAIServiceIdentityScope(principal);
            using var invocationScope = AIInvocationScope.Begin();
            invocationScope.Context.ToolExecutionContext = new AIToolExecutionContext(profile);

            var context = await _completionContextBuilder.BuildAsync(profile);
            invocationScope.Context.CompletionContext = context;

            // The data source search tool reads the data source from the invocation, not from the completion context.
            invocationScope.Context.DataSourceId = context.DataSourceId;

            // The completion service is called directly, not through the orchestrator, so the profile's tools are
            // attached here or the model sees none. The registry offers only those the identity above may use, and each
            // call is checked again for it. Every scope is opened in this method: one opened in an async helper would end
            // when the helper returned, before the model calls a tool.
            await AIConversationTools.AttachAsync(_toolRegistry, context, []);
            var deployment = await _deploymentManager.ResolveSlotAsync(AIDeploymentSlotNames.Chat, deploymentName: context.ChatDeploymentName)

            ?? throw new InvalidOperationException("Unable to resolve a chat deployment for the profile.");

            using var usageScope = AIUsageScope.Begin(contextType: AIUsageCategories.Workflow);
            using var agentScope = AIAgentUsageScope.Begin(profile);
            var completion = await _completionService.CompleteAsync(deployment, [new ChatMessage(ChatRole.User, userPrompt.Trim())], context);

            var answer = completion.GetAnswerText();

            if (string.IsNullOrEmpty(answer))
            {
                return Outcome("Drew Blank");
            }

            var value = new AIResponseMessage
            {
                Content = answer,
            };

            workflowContext.Output[ResultPropertyName ?? "ChatResponse"] = value;

            return Outcome("Done");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "An error occurred while completing the AI task.");

            return Outcome("Failed");
        }
    }
}
