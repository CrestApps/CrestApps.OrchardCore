using System.Security.Claims;
using CrestApps.Core;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Completions;
using CrestApps.Core.AI.Deployments;
using CrestApps.Core.AI.Handlers;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Models;
using CrestApps.Core.Security;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.AI.Core.ServiceIdentity;
using CrestApps.OrchardCore.AI.Core.Workflows;
using CrestApps.OrchardCore.AI.Workflows.Models;
using CrestApps.OrchardCore.Tests.AI.ServiceIdentity;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore;
using OrchardCore.Security;
using OrchardCore.Security.AuthorizationHandlers;
using OrchardCore.Security.Permissions;
using OrchardCore.Security.Services;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;

namespace CrestApps.OrchardCore.Tests.AI.Workflows;

/// <summary>
/// The workflow AI tasks call the completion service directly, not through the orchestrator. Before, they never attached
/// a tool, so the model saw none, not even the ones ticked on the task. They now offer the ticked tools that the task's
/// service identity may use, through the access gate, and the tools run as that identity: never as whoever triggered the
/// workflow.
/// </summary>
public sealed class WorkflowAITaskToolTests
{
    private const string SendNoticeTool = "sendNotice";
    private const string ManageOrderTool = "manageOrder";
    private const string LookupStatusTool = "lookupStatus";
    private const string NotTickedTool = "notTicked";

    [Fact]
    public async Task TheDirectConfigTask_OffersTheTickedToolsItsRoleMayUse_AndRunsThemAsThatRole()
    {
        // Arrange
        var harness = new Harness();
        var task = harness.CreateConfigTask([SendNoticeTool, ManageOrderTool, LookupStatusTool], roleName: "Notifier");

        // Act
        var outcome = await harness.ExecuteAsync(task);

        // Assert
        Assert.Equal(["Done"], outcome);

        // Send notice is ticked and the Notifier role holds its permission. Manage order is ticked, but the gate refuses it
        // for the role. The tool that is not ticked is never offered.
        Assert.Equal([LookupStatusTool, SendNoticeTool], harness.Completion.OfferedToolNames.Order(StringComparer.Ordinal));

        // The tool ran as the Notifier role's service identity, not as the administrator who triggered the workflow.
        var caller = harness.CallerOf(SendNoticeTool);
        Assert.Equal("Notifier", AIServiceIdentityPrincipals.GetGrantingRole(caller));
        Assert.True(AIServiceIdentity.IsServicePrincipal(caller));
        Assert.NotSame(harness.TriggeringUser, caller);
    }

    [Fact]
    public async Task TheDirectConfigTask_WithoutARole_OffersOnlyTheTickedToolsAVisitorMayUse()
    {
        // Arrange
        var harness = new Harness();
        var task = harness.CreateConfigTask([SendNoticeTool, ManageOrderTool, LookupStatusTool], roleName: null);

        // Act
        await harness.ExecuteAsync(task);

        // Assert: the administrator who triggered the workflow holds every permission, but the tools run as a visitor.
        Assert.Equal([LookupStatusTool], harness.Completion.OfferedToolNames);
        Assert.False(harness.CallerOf(LookupStatusTool)?.Identity?.IsAuthenticated ?? false);
    }

    [Fact]
    public async Task TheProfileTask_OffersTheProfilesToolsItsRoleMayUse_AndRunsThemAsThatRole()
    {
        // Arrange
        var harness = new Harness();
        var task = harness.CreateProfileTask([SendNoticeTool, ManageOrderTool], roleName: "Notifier");

        // Act
        var outcome = await harness.ExecuteAsync(task);

        // Assert
        Assert.Equal(["Done"], outcome);
        Assert.Equal([SendNoticeTool], harness.Completion.OfferedToolNames);
        Assert.Equal("Notifier", AIServiceIdentityPrincipals.GetGrantingRole(harness.CallerOf(SendNoticeTool)));
    }

    [Fact]
    public async Task TheProfileTask_RunAsARoleThatHoldsThePermission_IsOfferedTheToolTheNotifierIsRefused()
    {
        // Arrange
        var harness = new Harness();
        var task = harness.CreateProfileTask([SendNoticeTool, ManageOrderTool], roleName: "Support");

        // Act
        await harness.ExecuteAsync(task);

        // Assert
        Assert.Equal([ManageOrderTool, SendNoticeTool], harness.Completion.OfferedToolNames.Order(StringComparer.Ordinal));
        Assert.Equal("Support", AIServiceIdentityPrincipals.GetGrantingRole(harness.CallerOf(ManageOrderTool)));
    }

    [Fact]
    public async Task TheDirectConfigTask_WithAnEmptyAnswer_ReturnsTheDrewBlankOutcomeItDeclares()
    {
        // Arrange
        var harness = new Harness();
        harness.Completion.Answer = string.Empty;
        var task = harness.CreateConfigTask([], roleName: null);

        // Act
        var outcome = await harness.ExecuteAsync(task);

        // Assert
        AssertDeclaredDrewBlank(task, outcome);
    }

    [Fact]
    public async Task TheProfileTask_WithAnEmptyAnswer_ReturnsTheDrewBlankOutcomeItDeclares()
    {
        // Arrange
        var harness = new Harness();
        harness.Completion.Answer = string.Empty;
        var task = harness.CreateProfileTask([], roleName: null);

        // Act
        var outcome = await harness.ExecuteAsync(task);

        // Assert
        AssertDeclaredDrewBlank(task, outcome);
    }

    /// <summary>
    /// Orchard Core follows a branch only when the returned outcome equals the saved transition's name, casing included.
    /// Saved workflows hold "Drew Blank", so neither the declared nor the returned name may change.
    /// </summary>
    private static void AssertDeclaredDrewBlank(IActivity task, IEnumerable<string> outcome)
    {
        var returned = Assert.Single(outcome);

        Assert.Equal("Drew Blank", returned);
        Assert.Contains(returned, task.GetPossibleOutcomes(null, null).Select(possible => possible.Name));
    }

    private sealed class Harness
    {
        private readonly IServiceProvider _services;
        private readonly CallLog _calls = new();
        private readonly ErrorLog _errors = new();

        public Harness()
        {
            var services = new ServiceCollection();
            services.AddLogging(logging => logging.AddProvider(_errors));
            services.AddAuthorizationCore();
            services.AddSingleton<IPermissionGrantingService, DefaultPermissionGrantingService>();
            services.AddScoped<IAuthorizationHandler, PermissionHandler>();
            services.AddScoped<IAuthorizationHandler, AIServiceIdentityPermissionHandler>();
            services.AddScoped<IAuthorizationHandler, AdministratorHandler>();
            services.AddOptions<AIServiceIdentityOptions>();
            services.AddSingleton(AIServiceIdentityTests.CreateRoleService());
            services.AddSingleton(AIServiceIdentityTests.CreatePermissionService());
            services.AddScoped<AIServiceIdentityRoles>();

            services.AddCoreServices();
            services.AddCoreAIOrchestration();
            services.AddScoped(_ => Mock.Of<IAIProfileManager>());
            services.Replace(ServiceDescriptor.Scoped<IAIToolAccessGate, OrchardCoreAIToolAccessGate>());
            services.Replace(ServiceDescriptor.Scoped<IAIServiceIdentityProvider, OrchardCoreAIServiceIdentityProvider>());

            services.AddSingleton(_calls);
            services.AddCoreAITool<SendNotice>(SendNoticeTool).AsWrite().Selectable().RequirePermission(AIServiceIdentityTests.SendNotifications);
            services.AddCoreAITool<ManageOrder>(ManageOrderTool).AsWrite().Selectable().RequirePermission(AIServiceIdentityTests.ManageOrders);
            services.AddCoreAITool<LookupStatus>(LookupStatusTool).AsRead().Selectable().AnonymousSafe();
            services.AddCoreAITool<NotTicked>(NotTickedTool).AsRead().Selectable().AnonymousSafe();

            _services = services.BuildServiceProvider().CreateScope().ServiceProvider;
            Completion = new RecordingCompletionService(_services);
        }

        /// <summary>
        /// Gets the administrator who triggered the workflow: the request's user while the task runs.
        /// </summary>
        public ClaimsPrincipal TriggeringUser { get; } = new(new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, "admin"),
                new Claim(ClaimTypes.Role, "Administrator"),
            ],
            "Identity.Application"));

        public RecordingCompletionService Completion { get; }

        public ClaimsPrincipal CallerOf(string toolName)
        {
            Assert.True(
                _calls.Calls.Exists(call => call.ToolName == toolName),
                $"'{toolName}' did not run: {(Completion.Results.TryGetValue(toolName, out var result) ? result : "not called")} {string.Join(Environment.NewLine, _errors.Errors)}");

            return Assert.Single(_calls.Calls, call => call.ToolName == toolName).Caller;
        }

        public AICompletionWithConfigTask CreateConfigTask(string[] toolNames, string roleName)
            => new(
                new ContextBuilder(),
                Completion,
                CreateDeploymentManager(),
                LiquidDoubles.Manager(),
                _services.GetRequiredService<IToolRegistry>(),
                _services,
                NullLogger<AICompletionWithConfigTask>.Instance,
                new PassThroughStringLocalizer<AICompletionWithConfigTask>())
            {
                Interaction = new ChatInteraction { ItemId = "interaction", ToolNames = [.. toolNames] },
                PromptTemplate = "Tell the customer their order shipped.",
                RunToolsAsRoleName = roleName,
            };

        public AICompletionFromProfileTask CreateProfileTask(string[] toolNames, string roleName)
        {
            var profile = new AIProfile { ItemId = "profile", Name = "notices" };
            profile.Put(new FunctionInvocationMetadata { Names = toolNames });

            var profiles = new Mock<INamedCatalogManager<AIProfile>>();
            profiles
                .Setup(manager => manager.FindByIdAsync("profile", It.IsAny<CancellationToken>()))
                .ReturnsAsync(profile);

            return new(
                profiles.Object,
                Completion,
                CreateDeploymentManager(),
                LiquidDoubles.Manager(),
                new ContextBuilder(),
                _services.GetRequiredService<IToolRegistry>(),
                _services,
                NullLogger<AICompletionFromProfileTask>.Instance,
                new PassThroughStringLocalizer<AICompletionFromProfileTask>())
            {
                ProfileId = "profile",
                PromptTemplate = "Tell the customer their order shipped.",
                RunToolsAsRoleName = roleName,
            };
        }

        public async Task<IEnumerable<string>> ExecuteAsync(IActivity task)
        {
            var workflowContext = new WorkflowExecutionContext(
                new WorkflowType { WorkflowTypeId = "notify-on-ship" },
                new Workflow { WorkflowId = "instance-1" },
                null,
                null,
                null,
                null,
                null,
                [],
                null);

            var userAccessor = _services.GetRequiredService<IUserAccessor>();
            userAccessor.User = TriggeringUser;

            try
            {
                var result = await task.ExecuteAsync(workflowContext, null);

                return result.Outcomes;
            }
            finally
            {
                userAccessor.User = null;
            }
        }

        private static IAIDeploymentManager CreateDeploymentManager()
        {
            var deployments = new Mock<IAIDeploymentManager>();
            deployments
                .Setup(manager => manager.ResolveSlotAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IReadOnlyDictionary<string, string>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new AIDeployment { ItemId = "chat", Name = "chat", ConnectionName = "default" });

            return deployments.Object;
        }
    }

    /// <summary>
    /// Builds the context the way CrestApps.Core's builders do for the tools: the interaction's ticked tools, or the
    /// profile's selected ones.
    /// </summary>
    private sealed class ContextBuilder : IAICompletionContextBuilder
    {
        public ValueTask<AICompletionContext> BuildAsync(object resource, Action<AICompletionContext> configure = null, CancellationToken cancellationToken = default)
        {
            var context = new AICompletionContext
            {
                ChatDeploymentName = "chat",
                ToolNames = resource switch
                {
                    ChatInteraction interaction => interaction.ToolNames?.ToArray(),
                    AIProfile profile => profile.TryGet<FunctionInvocationMetadata>(out var metadata) ? metadata?.Names : null,
                    _ => null,
                },
            };

            configure?.Invoke(context);

            return ValueTask.FromResult(context);
        }
    }

    /// <summary>
    /// Stands in for the model: offers the completion's tools as CrestApps.Core's function invocation handler does, through
    /// the materializer, which checks each call with the access gate, and calls every tool it is offered with the request's
    /// services, as the function-invoking chat client does.
    /// </summary>
    private sealed class RecordingCompletionService : IAICompletionService
    {
        private readonly IServiceProvider _services;

        public RecordingCompletionService(IServiceProvider services)
        {
            _services = services;
        }

        /// <summary>
        /// Gets or sets the text the model answers with.
        /// </summary>
        public string Answer { get; set; } = "Sent.";

        public List<string> OfferedToolNames { get; } = [];

        public Dictionary<string, object> Results { get; } = [];

        public async Task<ChatResponse> CompleteAsync(AIDeployment deployment, IEnumerable<ChatMessage> messages, AICompletionContext context, CancellationToken cancellationToken = default)
        {
            if (context.AdditionalProperties.TryGetValue(FunctionInvocationAICompletionServiceHandler.ScopedEntriesKey, out var value) &&
                value is IReadOnlyList<ToolRegistryEntry> entries)
            {
                var materialized = await _services.GetRequiredService<IToolMaterializer>().MaterializeAsync(entries, new ToolMaterializationOptions(), cancellationToken);

                foreach (var function in materialized.Tools.OfType<AIFunction>().Where(function => IsTestTool(function.Name)))
                {
                    OfferedToolNames.Add(function.Name);
                    Results[function.Name] = await function.InvokeAsync(new AIFunctionArguments { Services = _services }, cancellationToken);
                }
            }

            return new ChatResponse(new ChatMessage(ChatRole.Assistant, Answer));
        }

        public IAsyncEnumerable<ChatResponseUpdate> CompleteStreamingAsync(AIDeployment deployment, IEnumerable<ChatMessage> messages, AICompletionContext context, CancellationToken cancellationToken = default)
            => throw new NotSupportedException("The workflow AI tasks do not stream.");

        // The registry also offers the system tools every completion gets; these tests look at the tools they register.
        private static bool IsTestTool(string name)
            => name is SendNoticeTool or ManageOrderTool or LookupStatusTool or NotTickedTool;
    }

    private sealed class CallLog
    {
        public List<(string ToolName, ClaimsPrincipal Caller)> Calls { get; } = [];
    }

    /// <summary>
    /// Keeps the errors the services log, so a failed check says why.
    /// </summary>
    private sealed class ErrorLog : ILoggerProvider, ILogger
    {
        public List<string> Errors { get; } = [];

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable BeginScope<TState>(TState state)
            where TState : notnull
            => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Warning;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception exception, Func<TState, Exception, string> formatter)
        {
            if (IsEnabled(logLevel))
            {
                lock (Errors)
                {
                    Errors.Add($"{formatter(state, exception)} {exception}");
                }
            }
        }

        public void Dispose()
        {
        }
    }

    private abstract class RecordingTool : AIFunction
    {
        private readonly IUserAccessor _userAccessor;
        private readonly CallLog _calls;
        private readonly string _name;

        protected RecordingTool(IUserAccessor userAccessor, CallLog calls, string name)
        {
            _userAccessor = userAccessor;
            _calls = calls;
            _name = name;
        }

        public override string Name => _name;

        protected override ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
        {
            _calls.Calls.Add((_name, _userAccessor.User));

            return ValueTask.FromResult<object>("done");
        }
    }

    private sealed class SendNotice(IUserAccessor userAccessor, CallLog calls) : RecordingTool(userAccessor, calls, SendNoticeTool);

    private sealed class ManageOrder(IUserAccessor userAccessor, CallLog calls) : RecordingTool(userAccessor, calls, ManageOrderTool);

    private sealed class LookupStatus(IUserAccessor userAccessor, CallLog calls) : RecordingTool(userAccessor, calls, LookupStatusTool);

    private sealed class NotTicked(IUserAccessor userAccessor, CallLog calls) : RecordingTool(userAccessor, calls, NotTickedTool);

    /// <summary>
    /// Grants the Administrator role every permission, as Orchard Core does, so the triggering user could call every tool.
    /// </summary>
    private sealed class AdministratorHandler : AuthorizationHandler<PermissionRequirement>
    {
        protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
        {
            if (context.User.IsInRole("Administrator"))
            {
                context.Succeed(requirement);
            }

            return Task.CompletedTask;
        }
    }

    private sealed class PassThroughStringLocalizer<T> : IStringLocalizer<T>
    {
        public LocalizedString this[string name] => new(name, name);

        public LocalizedString this[string name, params object[] arguments] => new(name, string.Format(System.Globalization.CultureInfo.InvariantCulture, name, arguments));

        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => [];
    }
}
