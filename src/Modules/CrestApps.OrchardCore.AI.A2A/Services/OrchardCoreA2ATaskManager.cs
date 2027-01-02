using System.Runtime.CompilerServices;
using System.Security.Claims;
using System.Threading.Channels;
using A2A;
using CrestApps.Core.AI.A2A.Models;
using CrestApps.Core.AI.Completions;
using CrestApps.Core.AI.Deployments;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.OrchardCore;
using CrestApps.OrchardCore.AI.A2A.Services;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Modules;

namespace CrestApps.Core.AI.A2A.Services;

/// <summary>
/// Routes incoming A2A messages to local AI Agent profiles.
/// </summary>
internal sealed class OrchardCoreA2ARequestHandler : IA2ARequestHandler
{
    private const string NoResponseMessage = "The agent did not produce a response.";

    /// <summary>
    /// The most chunks of a streamed answer held while the client reads them.
    /// </summary>
    private const int StreamedChunkCapacity = 256;

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="OrchardCoreA2ARequestHandler"/> class.
    /// </summary>
    /// <param name="httpContextAccessor">The HTTP context accessor.</param>
    /// <param name="clock">The clock.</param>
    public OrchardCoreA2ARequestHandler(
        IHttpContextAccessor httpContextAccessor,
        IClock clock)
    {
        _httpContextAccessor = httpContextAccessor;
        _clock = clock;
    }

    /// <inheritdoc/>
    public async Task<SendMessageResponse> SendMessageAsync(SendMessageRequest request, A2ARequestContext requestContext, CancellationToken cancellationToken)
    {
        EnsureStartsANewTask(request);

        var services = GetRequestServices();
        var context = await CreateExecutionContextAsync(services, request, cancellationToken);

        if (!string.IsNullOrWhiteSpace(context.ErrorMessage))
        {
            return new SendMessageResponse
            {
                Message = CreateAgentMessage(context.ContextId, context.ErrorMessage),
            };
        }

        try
        {
            // The access gate decides the call right before the agent runs, and the call is audited, as an MCP client's
            // call of an agent is. A refused call is answered as an agent that is not found.
            var (_, text) = await A2AExposedAgents.RunAsync(
                services,
                context.Caller,
                context.Profile,
                async token =>
                {
                    using var agentScope = AIAgentUsageScope.Begin(context.Profile);
                    var (completionService, completionContext, deployment) = await PrepareCompletionAsync(services, context.Profile, token);

                    var completion = await completionService.CompleteAsync(
                        deployment,
                        [new ChatMessage(ChatRole.User, context.Prompt)],
                        completionContext,
                        token);

                    var responseText = completion.Messages.FirstOrDefault()?.Text;

                    return !string.IsNullOrEmpty(responseText) ? responseText : NoResponseMessage;
                },
                cancellationToken);

            return new SendMessageResponse
            {
                Message = CreateAgentMessage(context.ContextId, text),
            };
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            var logger = services.GetRequiredService<ILogger<OrchardCoreA2ARequestHandler>>();
            logger.LogError(ex, "Failed to execute agent '{AgentName}'.", context.Profile?.Name);

            return new SendMessageResponse
            {
                Message = CreateAgentMessage(context.ContextId, $"An error occurred while executing agent '{context.Profile?.Name}'."),
            };
        }
    }

    /// <inheritdoc/>
    public async IAsyncEnumerable<StreamResponse> SendStreamingMessageAsync(
        SendMessageRequest request,
        A2ARequestContext requestContext,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        EnsureStartsANewTask(request);

        var services = GetRequestServices();
        var context = await CreateExecutionContextAsync(services, request, cancellationToken);
        var taskId = Guid.NewGuid().ToString();

        if (!string.IsNullOrWhiteSpace(context.ErrorMessage))
        {
            yield return CreateStatusUpdate(taskId, context.ContextId, TaskState.Failed, _clock.UtcNow, context.ErrorMessage);
            yield break;
        }

        // The agent runs in its own task, behind the same access check and audit as the non-streaming path, and hands
        // each chunk over as it comes. The task starts here so it carries the caller and the call path it is named for.
        // The channel holds a bounded number of chunks: a client that reads slowly slows the run down instead of letting
        // the server buffer the whole answer in memory.
        var chunks = Channel.CreateBounded<string>(new BoundedChannelOptions(StreamedChunkCapacity)
        {
            SingleReader = true,
            SingleWriter = true,
            FullMode = BoundedChannelFullMode.Wait,
        });

        // A client that stops reading the stream ends the run with it: the run is cancelled and awaited before the
        // request ends, so it never outlives the request's services and its failure is never left unobserved.
        using var runCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var run = RunStreamingAsync(services, context, chunks.Writer, runCancellation.Token);
        var completed = false;

        try
        {
            yield return CreateStatusUpdate(taskId, context.ContextId, TaskState.Working, _clock.UtcNow);

            await foreach (var chunk in chunks.Reader.ReadAllAsync(cancellationToken))
            {
                yield return new StreamResponse
                {
                    ArtifactUpdate = new TaskArtifactUpdateEvent
                    {
                        TaskId = taskId,
                        ContextId = context.ContextId,
                        Artifact = new Artifact
                        {
                            Parts = [Part.FromText(chunk)],
                        },
                    },
                };
            }

            // The client read the whole stream: the run is observed here, and a failure of its own is answered as one.
            completed = true;
            var (ran, finalText) = await ObserveRunAsync(run, context, services);

            yield return CreateStatusUpdate(taskId, context.ContextId, ran ? TaskState.Completed : TaskState.Failed, _clock.UtcNow, finalText);
        }
        finally
        {
            if (!completed)
            {
                await StopRunAsync(run, runCancellation, services);
            }
        }
    }

    private static async Task<(bool Ran, string Text)> ObserveRunAsync(Task<(bool Ran, string Text)> run, A2AExecutionContext context, IServiceProvider services)
    {
        try
        {
            return await run;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            services.GetRequiredService<ILogger<OrchardCoreA2ARequestHandler>>()
                .LogError(ex, "Failed to execute agent '{AgentName}'.", context.Profile?.Name);

            return (false, $"An error occurred while executing agent '{context.Profile?.Name}'.");
        }
    }

    private static async Task StopRunAsync(Task<(bool Ran, string Text)> run, CancellationTokenSource runCancellation, IServiceProvider services)
    {
        if (!run.IsCompleted)
        {
            await runCancellation.CancelAsync();
        }

        try
        {
            await run;
        }
        catch (OperationCanceledException)
        {
            // The client left; the run was cancelled with it.
        }
        catch (Exception ex)
        {
            services.GetRequiredService<ILogger<OrchardCoreA2ARequestHandler>>()
                .LogWarning(ex, "A streamed A2A agent run failed after its client stopped reading the stream.");
        }
    }

    private static void EnsureStartsANewTask(SendMessageRequest request)
    {
        // The host keeps no tasks, so a message naming a task cannot continue one: it is answered as if no task had the id,
        // as CrestApps.Core's A2A hosts answer it.
        if (request?.Message?.TaskId is { } taskId)
        {
            throw new A2AException($"Task '{taskId}' not found.", A2AErrorCode.TaskNotFound);
        }
    }

    private static async Task<(bool Ran, string Text)> RunStreamingAsync(
        IServiceProvider services,
        A2AExecutionContext context,
        ChannelWriter<string> chunks,
        CancellationToken cancellationToken)
    {
        try
        {
            return await A2AExposedAgents.RunAsync(
                services,
                context.Caller,
                context.Profile,
                async token =>
                {
                    using var agentScope = AIAgentUsageScope.Begin(context.Profile);
                    var (completionService, completionContext, deployment) = await PrepareCompletionAsync(services, context.Profile, token);
                    var responseText = new System.Text.StringBuilder();

                    await foreach (var update in completionService.CompleteStreamingAsync(
                        deployment,
                        [new ChatMessage(ChatRole.User, context.Prompt)],
                        completionContext,
                        token))
                    {
                        var chunk = update.Text;

                        if (string.IsNullOrEmpty(chunk))
                        {
                            continue;
                        }

                        responseText.Append(chunk);

                        await chunks.WriteAsync(chunk, token);
                    }

                    return responseText.Length > 0 ? responseText.ToString() : NoResponseMessage;
                },
                cancellationToken);
        }
        finally
        {
            chunks.TryComplete();
        }
    }

    private static async Task<(IAICompletionService Service, AICompletionContext Context, AIDeployment Deployment)> PrepareCompletionAsync(
        IServiceProvider services,
        AIProfile profile,
        CancellationToken cancellationToken)
    {
        var completionService = services.GetRequiredService<IAICompletionService>();
        var completionContextBuilder = services.GetRequiredService<IAICompletionContextBuilder>();
        var deploymentManager = services.GetRequiredService<IAIDeploymentManager>();

        var completionContext = await completionContextBuilder.BuildAsync(profile, cancellationToken: cancellationToken);
        completionContext.DisableTools = true;
        completionContext.AdditionalProperties[AICompletionContextKeys.UsageContextType] = AIUsageCategories.AgentToAgent;

        var deployment = await deploymentManager.ResolveSlotAsync(
            AIDeploymentSlotNames.Chat,
            deploymentName: completionContext.ChatDeploymentName,
            cancellationToken: cancellationToken)
            ?? throw new InvalidOperationException($"Unable to resolve a chat deployment for profile '{profile.Name}'.");

        return (completionService, completionContext, deployment);
    }

    /// <inheritdoc/>
    public Task<AgentTask> GetTaskAsync(GetTaskRequest request, A2ARequestContext requestContext, CancellationToken cancellationToken)
        => throw new A2AException("Task retrieval is not supported by this A2A host.", A2AErrorCode.UnsupportedOperation);

    /// <inheritdoc/>
    public Task<ListTasksResponse> ListTasksAsync(ListTasksRequest request, A2ARequestContext requestContext, CancellationToken cancellationToken)
        => Task.FromResult(new ListTasksResponse
        {
            Tasks = [],
        });

    /// <inheritdoc/>
    public Task<AgentTask> CancelTaskAsync(CancelTaskRequest request, A2ARequestContext requestContext, CancellationToken cancellationToken)
        => throw new A2AException("Task cancellation is not supported by this A2A host.", A2AErrorCode.UnsupportedOperation);

    /// <inheritdoc/>
    public IAsyncEnumerable<StreamResponse> SubscribeToTaskAsync(SubscribeToTaskRequest request, A2ARequestContext requestContext, CancellationToken cancellationToken)
        => throw new A2AException("Task subscription is not supported by this A2A host.", A2AErrorCode.UnsupportedOperation);

    /// <inheritdoc/>
    public Task<TaskPushNotificationConfig> CreateTaskPushNotificationConfigAsync(TaskPushNotificationConfig config, A2ARequestContext requestContext, CancellationToken cancellationToken)
        => throw new A2AException("Push notifications are not supported by this A2A host.", A2AErrorCode.PushNotificationNotSupported);

    /// <inheritdoc/>
    public Task<TaskPushNotificationConfig> GetTaskPushNotificationConfigAsync(GetTaskPushNotificationConfigRequest request, A2ARequestContext requestContext, CancellationToken cancellationToken)
        => throw new A2AException("Push notifications are not supported by this A2A host.", A2AErrorCode.PushNotificationNotSupported);

    /// <inheritdoc/>
    public Task<ListTaskPushNotificationConfigsResponse> ListTaskPushNotificationConfigsAsync(ListTaskPushNotificationConfigsRequest request, A2ARequestContext requestContext, CancellationToken cancellationToken)
        => throw new A2AException("Push notifications are not supported by this A2A host.", A2AErrorCode.PushNotificationNotSupported);

    /// <inheritdoc/>
    public Task DeleteTaskPushNotificationConfigAsync(DeleteTaskPushNotificationConfigRequest request, A2ARequestContext requestContext, CancellationToken cancellationToken)
        => throw new A2AException("Push notifications are not supported by this A2A host.", A2AErrorCode.PushNotificationNotSupported);

    /// <inheritdoc/>
    public async Task<AgentCard> GetExtendedAgentCardAsync(GetExtendedAgentCardRequest request, A2ARequestContext requestContext, CancellationToken cancellationToken)
    {
        var services = GetRequestServices();
        var options = services.GetRequiredService<IOptions<A2AHostOptions>>().Value;
        var profiles = await A2AExposedAgents.GetAsync(services, _httpContextAccessor.HttpContext?.User, cancellationToken);
        var agentUrl = BuildAgentUrl();

        if (options.ExposeAgentsAsSkill)
        {
            return BuildSkillModeCard(agentUrl, profiles);
        }

        var agentName = _httpContextAccessor.HttpContext?.Request.Query["agent"].FirstOrDefault();
        var targetProfile = ResolveAgentProfile(profiles, agentName);

        return targetProfile is not null
            ? BuildAgentCard(targetProfile, agentUrl)
            : BuildSkillModeCard(agentUrl, profiles);
    }

    internal static AgentCard BuildSkillModeCard(string agentUrl, IEnumerable<AIProfile> profiles)
    {
        var skills = new List<AgentSkill>();

        if (profiles is not null)
        {
            foreach (var profile in profiles)
            {
                skills.Add(new AgentSkill
                {
                    Id = profile.Name,
                    Name = profile.DisplayText ?? profile.Name,
                    Description = profile.Description,
                    Tags = ["agent"],
                });
            }
        }

        return new AgentCard
        {
            Name = "Orchard Core A2A Host",
            Description = "Exposes Orchard Core AI Agent profiles via the Agent-to-Agent protocol.",
            SupportedInterfaces = [CreateAgentInterface(agentUrl)],
            Version = CrestAppsManifestConstants.Version,
            DefaultInputModes = ["text"],
            DefaultOutputModes = ["text"],
            Capabilities = new AgentCapabilities
            {
                Streaming = true,
            },
            Skills = skills,
        };
    }

    internal static AgentCard BuildAgentCard(AIProfile profile, string agentUrl)
    {
        return new AgentCard
        {
            Name = profile.DisplayText ?? profile.Name,
            Description = profile.Description ?? $"AI Agent: {profile.DisplayText ?? profile.Name}",
            SupportedInterfaces = [CreateAgentInterface(agentUrl)],
            Version = CrestAppsManifestConstants.Version,
            DefaultInputModes = ["text"],
            DefaultOutputModes = ["text"],
            Capabilities = new AgentCapabilities
            {
                Streaming = true,
            },
        };
    }

    private static AgentInterface CreateAgentInterface(string agentUrl)
    {
        return new AgentInterface
        {
            Url = agentUrl,
            ProtocolBinding = ProtocolBindingNames.JsonRpc,
        };
    }

    private async Task<A2AExecutionContext> CreateExecutionContextAsync(
        IServiceProvider services,
        SendMessageRequest request,
        CancellationToken cancellationToken)
    {
        var message = request.Message;
        var contextId = message?.ContextId ?? Guid.NewGuid().ToString();
        var prompt = message?.Parts?.FirstOrDefault(part => !string.IsNullOrWhiteSpace(part.Text))?.Text;
        var caller = _httpContextAccessor.HttpContext?.User;

        if (string.IsNullOrWhiteSpace(prompt))
        {
            return new A2AExecutionContext(contextId, null, null, caller, "No text message was provided.");
        }

        var options = services.GetRequiredService<IOptions<A2AHostOptions>>().Value;

        // Only the agents the host exposes, the caller may chat with and their own rule offers to the caller can run.
        var (targetProfile, error) = await A2AExposedAgents.ResolveAsync(services, caller, GetRequestedAgentName(options, message), cancellationToken);

        return targetProfile is null
            ? new A2AExecutionContext(contextId, prompt, null, caller, error)
            : new A2AExecutionContext(contextId, prompt, targetProfile, caller, null);
    }

    private string GetRequestedAgentName(A2AHostOptions options, Message message)
    {
        if (!options.ExposeAgentsAsSkill)
        {
            var agentName = _httpContextAccessor.HttpContext?.Request.Query["agent"].FirstOrDefault();

            if (!string.IsNullOrEmpty(agentName))
            {
                return agentName;
            }
        }

        if (message?.Metadata?.TryGetValue("agentName", out var agentNameElement) == true)
        {
            var metaAgentName = agentNameElement.GetString();

            if (!string.IsNullOrEmpty(metaAgentName))
            {
                return metaAgentName;
            }
        }

        return null;
    }

    private IServiceProvider GetRequestServices()
    {
        return _httpContextAccessor.HttpContext?.RequestServices
            ?? throw new InvalidOperationException("Request services are not available.");
    }

    private string BuildAgentUrl()
    {
        var request = _httpContextAccessor.HttpContext?.Request;

        if (request is null)
        {
            return "/a2a";
        }

        return $"{request.Scheme}://{request.Host}/a2a";
    }

    private static AIProfile ResolveAgentProfile(IEnumerable<AIProfile> profiles, string agentName)
    {
        if (string.IsNullOrEmpty(agentName) || profiles is null)
        {
            return null;
        }

        return profiles.FirstOrDefault(p =>
            string.Equals(p.Name, agentName, StringComparison.OrdinalIgnoreCase));
    }

    private static StreamResponse CreateStatusUpdate(string taskId, string contextId, TaskState state, DateTime utcNow, string message = null)
    {
        return new StreamResponse
        {
            StatusUpdate = new TaskStatusUpdateEvent
            {
                TaskId = taskId,
                ContextId = contextId,
                Status = new global::A2A.TaskStatus
                {
                    State = state,
                    Message = !string.IsNullOrEmpty(message)
                        ? CreateAgentMessage(contextId, message)
                        : null,
                    Timestamp = new DateTimeOffset(DateTime.SpecifyKind(utcNow, DateTimeKind.Utc)),
                },
            },
        };
    }

    private static Message CreateAgentMessage(string contextId, string text)
    {
        return new Message
        {
            Role = Role.Agent,
            MessageId = Guid.NewGuid().ToString(),
            ContextId = contextId,
            Parts = [Part.FromText(text)],
        };
    }

    private sealed record A2AExecutionContext(
        string ContextId,
        string Prompt,
        AIProfile Profile,
        ClaimsPrincipal Caller,
        string ErrorMessage);
}
