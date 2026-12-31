using CrestApps.Core;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Chat;
using CrestApps.Core.AI.Completions;
using CrestApps.Core.AI.Deployments;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Orchestration;
using CrestApps.Core.Services;
using CrestApps.Core.Support;
using CrestApps.Core.Templates.Services;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.ApiKeys;
using CrestApps.OrchardCore.AI.Core.Conversations;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.AI.Endpoints.Models;
using Cysharp.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore;
using OrchardCore.RateLimits;

namespace CrestApps.OrchardCore.AI.Endpoints.Api;

internal static class ApiAICompletionEndpoint
{
    /// <summary>
    /// Maps the API endpoint for AI chat completion requests.
    /// </summary>
    /// <typeparam name="T">The type used for logger category resolution.</typeparam>
    /// <param name="builder">The endpoint route builder to add the endpoint to.</param>
    /// <returns>The <see cref="IEndpointRouteBuilder"/> for chaining.</returns>
    public static IEndpointRouteBuilder AddApiAICompletionEndpoint<T>(this IEndpointRouteBuilder builder)
    {
        _ = builder.MapPost("api/ai/completion/chat", HandleAsync<T>)
            .AddEndpointFilter(ScopeLogsAsync<T>)
            .AddEndpointFilter<AICompletionQuotaFilter>()
            .DisableAntiforgery()
            .RequireAuthorization(new AuthorizeAttribute { AuthenticationSchemes = AIApiKeys.ApiSchemes })
            .WithTags(AIConversationsApiEndpoints.ChatTag)
            .WithName("CompleteAIChat")
            .WithRateLimitGroup(AIConstants.RateLimitGroups.ChatApi)
            .WithSummary("Sends a prompt to a chat AI profile and returns its reply, in a new or an existing session.");

        return builder;
    }

    /// <summary>
    /// Puts the profile and the session in the scope of every log line the request writes. The hubs get that scope from
    /// CrestApps.Core; this endpoint runs the orchestrator directly, so it adds it itself.
    /// </summary>
    /// <typeparam name="T">The type used for logger category resolution.</typeparam>
    /// <param name="context">The endpoint invocation.</param>
    /// <param name="next">The endpoint.</param>
    /// <returns>The endpoint's result.</returns>
    private static async ValueTask<object> ScopeLogsAsync<T>(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var request = context.Arguments.OfType<AICompletionRequest>().FirstOrDefault();
        var logger = context.HttpContext.RequestServices.GetRequiredService<ILogger<T>>();

        using var logScope = logger.BeginScope(new Dictionary<string, object>
        {
            ["ProfileId"] = request?.ProfileId?.SanitizeLogValue(),
            ["SessionId"] = request?.SessionId?.SanitizeLogValue(),
        });

        return await next(context);
    }

    // An existing session still without a title gets one from the prompt: generated when the profile asks for it, and
    // the prompt itself otherwise.
    private static async Task SetBlankTitleAsync(
        AIChatSession chatSession,
        bool isNew,
        AIProfile profile,
        string userPrompt,
        IAICompletionService completionService,
        IAICompletionContextBuilder completionContextBuilder,
        ITemplateService aiTemplateService,
        IAIDeploymentManager deploymentManager)
    {
        if (isNew ||
            string.IsNullOrWhiteSpace(userPrompt) ||
            !(string.IsNullOrWhiteSpace(chatSession.Title) || chatSession.Title == AIConstants.DefaultBlankSessionTitle))
        {
            return;
        }

        var titleUserPrompt = BuildTitleUserPrompt(profile, userPrompt);

        if (profile.TitleType == AISessionTitleType.Generated)
        {
            chatSession.Title = await GetGeneratedTitleAsync(profile, titleUserPrompt, completionService, completionContextBuilder, aiTemplateService, deploymentManager);
        }

        if (string.IsNullOrWhiteSpace(chatSession.Title) || chatSession.Title == AIConstants.DefaultBlankSessionTitle)
        {
            chatSession.Title = Str.Truncate(titleUserPrompt, 255);
        }
    }

    private static async Task<IResult> HandleAsync<T>(
        [FromServices] IAuthorizationService authorizationService,
        [FromServices] INamedCatalogManager<AIProfile> chatProfileManager,
        [FromServices] IAIChatSessionManager sessionManager,
        [FromServices] IAIChatSessionPromptStore promptStore,
        [FromServices] IAIProfileTextRenderer textRenderer,
        [FromServices] IHttpContextAccessor httpContextAccessor,
        [FromServices] IAICompletionService completionService,
        [FromServices] IAICompletionContextBuilder completionContextBuilder,
        [FromServices] IOrchestrationContextBuilder orchestrationContextBuilder,
        [FromServices] IOrchestratorResolver orchestratorResolver,
        [FromServices] CitationReferenceCollector citationCollector,
        [FromServices] ITemplateService aiTemplateService,
        [FromServices] IAIDeploymentManager deploymentManager,
        [FromServices] ILogger<T> logger,
        [FromBody] AICompletionRequest requestData)
    {
        if (string.IsNullOrWhiteSpace(requestData.ProfileId))
        {
            return TypedResults.BadRequest();
        }

        using var usageScope = AIUsageScope.Begin(contextType: AIUsageCategories.Api);
        var profile = await chatProfileManager.FindByIdAsync(requestData.ProfileId);

        if (await AIProfileQueryAccess.CheckAsync(authorizationService, httpContextAccessor.HttpContext, profile) is { } refusal)
        {
            return refusal;
        }

        string userPrompt;
        bool isNew;
        AIChatSession chatSession;

        if (profile.Type == AIProfileType.TemplatePrompt)
        {
            if (string.IsNullOrWhiteSpace(requestData.SessionProfileId))
            {
                return TypedResults.ValidationProblem(new Dictionary<string, string[]>()
                {
                    { nameof(requestData.SessionProfileId), ["SessionProfileId is required"] },
                });
            }

            var parentProfile = await chatProfileManager.FindByIdAsync(requestData.SessionProfileId);

            // The template prompt runs in the session profile's chat, with its tools and data: the caller must be allowed to
            // chat with that profile too, not only to use the template.
            if (await AIProfileQueryAccess.CheckAsync(authorizationService, httpContextAccessor.HttpContext, parentProfile) is { } sessionRefusal)
            {
                return sessionRefusal;
            }

            (chatSession, isNew) = await GetSessionsAsync(sessionManager, requestData.SessionId, parentProfile, completionService, userPrompt: profile.Name, completionContextBuilder, aiTemplateService, deploymentManager);

            userPrompt = await textRenderer.RenderAsync(profile.PromptTemplate, new Dictionary<string, object>
            {
                ["Profile"] = profile,
                ["Session"] = chatSession,
            });

            if (string.IsNullOrWhiteSpace(userPrompt))
            {
                return TypedResults.ValidationProblem(new Dictionary<string, string[]>()
                {
                    { nameof(requestData.ProfileId), ["The prompt template of the profile is empty, isn't valid Liquid, or uses a filter that isn't available."] },
                });
            }
        }
        else
        {
            if (string.IsNullOrWhiteSpace(requestData.Prompt))
            {
                return TypedResults.ValidationProblem(new Dictionary<string, string[]>()
                {
                    { nameof(requestData.Prompt), ["Prompt is required"] },
                });
            }

            userPrompt = requestData.Prompt.Trim();

            if (profile.Type == AIProfileType.Utility)
            {
                return await GetUtilityMessageAsync(completionService, profile, userPrompt, completionContextBuilder, deploymentManager);
            }

            (chatSession, isNew) = await GetSessionsAsync(sessionManager, requestData.SessionId, profile, completionService, userPrompt, completionContextBuilder, aiTemplateService, deploymentManager);
        }

        await SetBlankTitleAsync(chatSession, isNew, profile, userPrompt, completionService, completionContextBuilder, aiTemplateService, deploymentManager);

        AIChatSessionPrompt message;

        using var invocationScope = AIInvocationScope.Begin();

        if (profile.Type == AIProfileType.TemplatePrompt)
        {
            var contextForTemplate = await completionContextBuilder.BuildAsync(profile);

            var templateDeployment = await deploymentManager.ResolveSlotAsync(AIDeploymentSlotNames.Chat, deploymentName: contextForTemplate.ChatDeploymentName);

            if (templateDeployment is null)
            {
                return TypedResults.BadRequest("Unable to resolve a chat deployment for the profile.");
            }

            var completion = await CompleteAsProfileAsync(profile, completionService, templateDeployment, userPrompt, contextForTemplate);

            var bestChoice = completion?.Messages?.FirstOrDefault();

            message = new AIChatSessionPrompt
            {
                ItemId = UniqueId.GenerateId(),
                SessionId = chatSession.SessionId,
                Role = ChatRole.Assistant,
                IsGeneratedPrompt = true,
                Title = profile.PromptSubject,
                Content = !string.IsNullOrEmpty(bestChoice?.Text)
                ? bestChoice.Text
                : AIConstants.DefaultBlankMessage,
            };
        }
        else
        {
            // At this point, we complete as standard chat.
            var userPromptRecord = new AIChatSessionPrompt
            {
                ItemId = UniqueId.GenerateId(),
                SessionId = chatSession.SessionId,
                Role = ChatRole.User,
                Content = userPrompt,
            };

            await promptStore.CreateAsync(userPromptRecord);

            var existingPrompts = await promptStore.GetPromptsAsync(chatSession.SessionId);

            var transcript = existingPrompts.Where(x => !x.IsGeneratedPrompt)
                .Select(prompt => new ChatMessage(prompt.Role, prompt.Content));

            // Build the orchestration context using the handler pipeline (same as the hubs).
            var orchestratorContext = await orchestrationContextBuilder.BuildAsync(profile, ctx =>
            {
                ctx.UserMessage = userPrompt;
                ctx.ConversationHistory = transcript.ToList();
                ctx.CompletionContext.AdditionalProperties[AICompletionContextKeys.Session] = chatSession;
            });

            // Store the session in the invocation context so document tools can resolve session documents.
            AIInvocationScope.Current.CompletionContext = orchestratorContext.CompletionContext;
            AIInvocationScope.Current.ChatSession = chatSession;
            AIInvocationScope.Current.Items[nameof(AIChatSession)] = chatSession;

            AIInvocationScope.Current.DataSourceId = orchestratorContext.CompletionContext.DataSourceId;

            // Resolve the orchestrator for this profile and execute the completion.
            var orchestrator = orchestratorResolver.Resolve(profile.OrchestratorName);

            var contentItemIds = new HashSet<string>();
            var references = new Dictionary<string, AICompletionReference>();

            using var builder = ZString.CreateStringBuilder();

            // Collect preemptive RAG references.
            citationCollector.CollectPreemptiveReferences(orchestratorContext, references, contentItemIds);

            await foreach (var chunk in orchestrator.ExecuteStreamingAsync(orchestratorContext))
            {
                if (!string.IsNullOrEmpty(chunk.Text))
                {
                    builder.Append(chunk.Text);
                }

                // Incrementally collect any new tool references.
                citationCollector.CollectToolReferences(references, contentItemIds);
            }

            // Final pass to collect any tool references added by the last tool call.
            citationCollector.CollectToolReferences(references, contentItemIds);

            message = new AIChatSessionPrompt
            {
                ItemId = UniqueId.GenerateId(),
                SessionId = chatSession.SessionId,
                Role = ChatRole.Assistant,
                Title = profile.PromptSubject,
                Content = builder.Length > 0
                    ? builder.ToString()
                    : AIConstants.DefaultBlankMessage,
                ContentItemIds = contentItemIds.ToList(),
                References = references,
            };
        }

        await promptStore.CreateAsync(message);

        // This endpoint runs no conversation turn handler. A chat that goes on with the session reports its turns from
        // here on, instead of everything that was said through this endpoint.
        chatSession.Put(new ReportedConversationTurns
        {
            LastPromptId = message.ItemId,
        });

        await sessionManager.SaveAsync(chatSession);

        return TypedResults.Ok(new AIChatResponse
        {
            Success = !string.IsNullOrEmpty(message.Content) && message.Content != AIConstants.DefaultBlankMessage,
            Type = profile.Type.ToString(),
            SessionId = chatSession.SessionId,
            IsNew = isNew,
            Message = new AIChatResponseMessageDetailed
            {
                Id = message.ItemId,
                Role = message.Role.Value,
                IsGeneratedPrompt = message.IsGeneratedPrompt,
                Title = message.Title,
                Content = message.Content,
                References = message.References,
                Appearance = message.GetOrCreate<AssistantMessageAppearance>(),
            },
        });
    }

    private static async Task<(AIChatSession ChatSession, bool IsNewSession)> GetSessionsAsync(IAIChatSessionManager sessionManager, string sessionId, AIProfile profile, IAICompletionService completionService, string userPrompt, IAICompletionContextBuilder completionContextBuilder, ITemplateService aiTemplateService, IAIDeploymentManager deploymentManager)
    {
        if (!string.IsNullOrWhiteSpace(sessionId))
        {
            var existingChatSession = await sessionManager.FindAsync(sessionId);

            if (existingChatSession != null && existingChatSession.ProfileId == profile.ItemId)
            {
                return (existingChatSession, false);
            }
        }

        // At this point, we need to create a new session.
        var chatSession = await sessionManager.NewAsync(profile, new NewAIChatSessionContext());
        var titleUserPrompt = BuildTitleUserPrompt(profile, userPrompt);

        if (profile.TitleType == AISessionTitleType.Generated)
        {
            // If we fail to set an AI generated title to the session, we'll use the user's prompt at the title.
            chatSession.Title = await GetGeneratedTitleAsync(profile, titleUserPrompt, completionService, completionContextBuilder, aiTemplateService, deploymentManager);
        }

        if (string.IsNullOrEmpty(chatSession.Title))
        {
            chatSession.Title = Str.Truncate(titleUserPrompt, 255);
        }

        return (chatSession, true);
    }

    private static async Task<string> GetGeneratedTitleAsync(
        AIProfile profile,
        string userPrompt,
        IAICompletionService completionService,
        IAICompletionContextBuilder completionContextBuilder,
        ITemplateService aiTemplateService,
        IAIDeploymentManager deploymentManager)
    {
        var titleSystemMessage = await aiTemplateService.RenderAsync(AITemplateIds.TitleGeneration);

        var context = await completionContextBuilder.BuildAsync(profile, c =>
        {
            c.SystemMessage = titleSystemMessage;
            c.FrequencyPenalty = 0;
            c.PresencePenalty = 0;

            c.TopP = 1;
            c.Temperature = 0;
            c.MaxTokens = 64; // 64 token to generate about 255 characters.

            // Avoid using tools or any data sources when generating title to reduce the used tokens.

            c.DataSourceId = null;
            c.DisableTools = true;
        });

        // Prefer utility deployment for title generation, fall back to chat.

        var deployment = await deploymentManager.ResolveUtilityOrDefaultAsync(
            utilityDeploymentName: context.UtilityDeploymentName,
            chatDeploymentName: context.ChatDeploymentName);

        if (deployment == null)
        {
            return Str.Truncate(userPrompt, 255);
        }

        using var usageScope = AIUsageScope.Begin(purpose: AIUsagePurposes.TitleGeneration);
        using var agentScope = AIAgentUsageScope.Begin(profile);
        var titleResponse = await completionService.CompleteAsync(
            deployment,
            [
            new (ChatRole.User, userPrompt),
        ], context);

        // If we fail to set an AI generated title to the session, we'll use the user's prompt at the title.

        return titleResponse.Messages.Count > 0

        ? Str.Truncate(titleResponse.Messages.First().Text, 255)
        : Str.Truncate(userPrompt, 255);
    }

    // The request carries no chat session, so the scope is what says whose usage it is.
    private static async Task<ChatResponse> CompleteAsProfileAsync(AIProfile profile, IAICompletionService completionService, AIDeployment deployment, string prompt, AICompletionContext context)
    {
        using var agentScope = AIAgentUsageScope.Begin(profile);

        return await completionService.CompleteAsync(deployment, [new ChatMessage(ChatRole.User, prompt)], context);
    }

    private static async Task<IResult> GetUtilityMessageAsync(IAICompletionService completionService, AIProfile profile, string prompt, IAICompletionContextBuilder completionContextBuilder, IAIDeploymentManager deploymentManager)
    {
        var context = await completionContextBuilder.BuildAsync(profile);

        var deployment = await deploymentManager.ResolveSlotAsync(AIDeploymentSlotNames.Chat, deploymentName: context.ChatDeploymentName);

        if (deployment is null)
        {
            return TypedResults.BadRequest("Unable to resolve a chat deployment for the profile.");
        }

        using var usageScope = AIUsageScope.Begin(purpose: AIUsageFeaturePurposes.Utility);
        var completion = await CompleteAsProfileAsync(profile, completionService, deployment, prompt, context);

        var result = new AIChatResponse
        {
            Success = completion.Messages.Count > 0,
            Type = nameof(AIProfileType.Utility),
            Message = new AIChatResponseMessageDetailed(),
        };

        if (completion.AdditionalProperties is not null)
        {
            if (completion.AdditionalProperties.TryGetValue<Dictionary<string, AICompletionReference>>("References", out var referenceItems))
            {
                result.Message.References = referenceItems;
            }
        }

        result.Message.Content = completion.Messages.FirstOrDefault()?.Text ?? AIConstants.DefaultBlankMessage;

        return TypedResults.Ok(result);
    }

    private static string BuildTitleUserPrompt(AIProfile profile, string userPrompt)
    {
        var trimmedUserPrompt = userPrompt?.Trim();
        var profileMetadata = profile.GetOrCreate<AIProfileMetadata>();
        var initialPrompt = profileMetadata.InitialPrompt?.Trim();

        if (string.IsNullOrWhiteSpace(initialPrompt))
        {
            return trimmedUserPrompt;
        }

        return string.IsNullOrWhiteSpace(trimmedUserPrompt)
        ? initialPrompt
        : $"{initialPrompt}\n\n{trimmedUserPrompt}";
    }
}
