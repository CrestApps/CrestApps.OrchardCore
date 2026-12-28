using System.Security.Claims;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.AI.A2A.Models;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.AI;
using CrestApps.OrchardCore.AI.A2A.Handlers;
using CrestApps.OrchardCore.AI.A2A.Models;
using CrestApps.OrchardCore.AI.AuditTrail;
using CrestApps.OrchardCore.AI.Core.AccessChanges;
using CrestApps.OrchardCore.AI.Core.ApiKeys;
using CrestApps.OrchardCore.AI.Core.ServiceIdentity;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.AI.Mcp.Drivers;
using CrestApps.OrchardCore.AI.Mcp.Handlers;
using CrestApps.OrchardCore.AI.WebMcp.Drivers;
using CrestApps.OrchardCore.AI.WebMcp.Models;
using CrestApps.OrchardCore.Tests.Architecture;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.AuditTrail.Services;
using OrchardCore.AuditTrail.Services.Models;
using OrchardCore.Entities;
using OrchardCore.Environment.Shell.Builders;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Recipes.Events;
using OrchardCore.Recipes.Models;
using OrchardCore.Settings;
using McpServerSettings = CrestApps.OrchardCore.AI.Mcp.Models.McpServerSettings;

namespace CrestApps.OrchardCore.Tests.AI.Access;

/// <summary>
/// Pins the record of every change to who may use an AI tool: the catalog handlers compare a record with how it was read,
/// the settings editors compare their switches and lists, and a change that lets in more is marked loosened.
/// </summary>
public sealed class AIToolAccessChangeTests
{
    private static readonly ClaimsPrincipal _editor = new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "u1"), new Claim(ClaimTypes.Name, "ana")], "Identity.Application"));

    /// <summary>
    /// Verifies that opening a tool instance to anyone is recorded as a loosening, with the rule before and after and the
    /// person who saved it.
    /// </summary>
    [Fact]
    public async Task AToolInstanceOpenedToAnyone_IsRecordedAsALoosening_ByItsEditor()
    {
        // Arrange
        var (recorder, sink) = CreateRecorder();
        var handler = new AIToolInstanceAccessChangeHandler(recorder);
        var instance = new AIToolInstance { ItemId = "i1", Name = "refunds" };
        instance.Put(new AIToolInstanceAccessMetadata { Callers = AIToolCallers.Permissions, Permissions = ["Refunds"], Kind = AIToolKind.Write });

        // Act
        await handler.LoadedAsync(new LoadedContext<AIToolInstance>(instance), TestContext.Current.CancellationToken);
        instance.Put(new AIToolInstanceAccessMetadata { Callers = AIToolCallers.Anyone, Kind = AIToolKind.Write });
        await handler.UpdatedAsync(new UpdatedContext<AIToolInstance>(instance), TestContext.Current.CancellationToken);

        // Assert
        var change = Assert.Single(sink.Changes);
        Assert.Equal(nameof(AIToolAccessResourceType.ToolInstance), change.ResourceType);
        Assert.Equal("i1", change.ResourceId);
        Assert.Equal("refunds", change.ResourceName);
        Assert.Equal(AIToolAccessSnapshots.Rule, change.Setting);
        Assert.Equal(AIToolAccessChangeTypes.Changed, change.Change);
        Assert.True(change.Loosened);
        Assert.Contains("Refunds", change.Before, StringComparison.Ordinal);
        Assert.Contains("Anyone", change.After, StringComparison.Ordinal);
        Assert.Equal("u1", change.ChangedById);
        Assert.Equal("ana", change.ChangedBy);
    }

    /// <summary>
    /// Verifies that tightening a rule is recorded but not as a loosening, and that a save that changes nothing is not
    /// recorded.
    /// </summary>
    [Fact]
    public async Task ATightenedRule_IsRecordedNotLoosened_AndASaveWithoutChange_IsNotRecorded()
    {
        // Arrange
        var (recorder, sink) = CreateRecorder();
        var handler = new AIToolInstanceAccessChangeHandler(recorder);
        var instance = new AIToolInstance { ItemId = "i1", Name = "refunds" };
        instance.Put(new AIToolInstanceAccessMetadata { Callers = AIToolCallers.SignedInUsers });

        // Act
        await handler.LoadedAsync(new LoadedContext<AIToolInstance>(instance), TestContext.Current.CancellationToken);
        instance.Put(new AIToolInstanceAccessMetadata { Callers = AIToolCallers.Permissions, Permissions = ["Refunds"] });
        await handler.UpdatedAsync(new UpdatedContext<AIToolInstance>(instance), TestContext.Current.CancellationToken);
        await handler.UpdatedAsync(new UpdatedContext<AIToolInstance>(instance), TestContext.Current.CancellationToken);

        // Assert
        var change = Assert.Single(sink.Changes);
        Assert.False(change.Loosened);
    }

    /// <summary>
    /// Verifies that a new agent open to signed-in users, always available and running its post-session work as a role,
    /// is recorded setting by setting, each a loosening against the defaults.
    /// </summary>
    [Fact]
    public async Task ANewOpenAgent_IsRecordedSettingBySetting()
    {
        // Arrange
        var (recorder, sink) = CreateRecorder();
        var handler = new AIProfileAccessChangeHandler(recorder);
        var agent = new AIProfile { ItemId = "a1", Name = "support", Type = AIProfileType.Agent };
        agent.Put(new AIAgentAccessMetadata { Callers = AIToolCallers.SignedInUsers });
        agent.Put(new AgentMetadata { Availability = AgentAvailability.AlwaysAvailable });
        agent.WithSettings(new AIServiceIdentitySettings { RoleName = "Support" });

        // Act
        await handler.CreatedAsync(new CreatedContext<AIProfile>(agent), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(3, sink.Changes.Count);
        Assert.All(sink.Changes, change => Assert.Equal(AIToolAccessChangeTypes.Added, change.Change));
        Assert.All(sink.Changes, change => Assert.True(change.Loosened, change.Setting));
        Assert.Equal(
            [AIToolAccessSnapshots.Rule, AIProfileAccessChangeHandler.Availability, AIProfileAccessChangeHandler.PostSessionRole],
            sink.Changes.Select(change => change.Setting).Order(StringComparer.Ordinal).ToArray().OrderBy(name => name == AIToolAccessSnapshots.Rule ? 0 : name == AIProfileAccessChangeHandler.Availability ? 1 : 2));
    }

    /// <summary>
    /// Verifies that a per-tool rule opened wider than its connection, and a remote tool accepted, are each recorded as a
    /// loosening of the MCP connection; revoking the tool is recorded as a change that is not.
    /// </summary>
    [Fact]
    public async Task AnMcpToolRuleOpened_AndAToolAccepted_AreLoosenings_ARevokeIsNot()
    {
        // Arrange
        var (recorder, sink) = CreateRecorder();
        var handler = new McpConnectionAccessChangeHandler(recorder);
        var connection = new McpConnection { ItemId = "c1", DisplayText = "Billing" };
        connection.Put(new McpConnectionAccessMetadata { Callers = AIToolCallers.Permissions, Permissions = ["Billing"] });
        connection.Put(new McpConnectionToolPins { Tools = new Dictionary<string, string> { ["lookup"] = "h1" } });

        // Act
        await handler.LoadedAsync(new LoadedContext<McpConnection>(connection), TestContext.Current.CancellationToken);
        var access = new McpConnectionAccessMetadata { Callers = AIToolCallers.Permissions, Permissions = ["Billing"] };
        access.Tools["refund"] = new AIToolConnectionAccessSettings { Callers = AIToolCallers.SignedInUsers };
        connection.Put(access);
        connection.Put(new McpConnectionToolPins { Tools = new Dictionary<string, string> { ["lookup"] = "h1", ["refund"] = "h2" } });
        await handler.UpdatedAsync(new UpdatedContext<McpConnection>(connection), TestContext.Current.CancellationToken);
        var opened = sink.Changes.ToList();
        sink.Changes.Clear();
        connection.Put(new McpConnectionToolPins { Tools = new Dictionary<string, string> { ["lookup"] = "h1" } });
        await handler.UpdatedAsync(new UpdatedContext<McpConnection>(connection), TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains(opened, change => change.Setting == McpConnectionAccessChangeHandler.ToolPrefix + "refund" && change.Loosened && change.Change == AIToolAccessChangeTypes.Added);
        Assert.Contains(opened, change => change.Setting == McpConnectionAccessChangeHandler.AcceptedTools && change.Loosened);
        var revoked = Assert.Single(sink.Changes);
        Assert.Equal(McpConnectionAccessChangeHandler.AcceptedTools, revoked.Setting);
        Assert.False(revoked.Loosened);
    }

    /// <summary>
    /// Verifies that the first save of a connection from before access rules, which writes out the default rule, is not
    /// recorded as an access change, and that a rule that differs from the default is.
    /// </summary>
    [Theory]
    [InlineData(AIToolCallers.Default, false)]
    [InlineData(AIToolCallers.SignedInUsers, true)]
    public async Task ARuleWrittenOutForTheFirstTime_IsRecorded_OnlyWhenItChangesAccess(AIToolCallers callers, bool recorded)
    {
        // Arrange
        var (recorder, sink) = CreateRecorder();
        var handler = new McpConnectionAccessChangeHandler(recorder);
        var connection = new McpConnection { ItemId = "c1", DisplayText = "Billing" };

        // Act
        await handler.LoadedAsync(new LoadedContext<McpConnection>(connection), TestContext.Current.CancellationToken);
        connection.Put(new McpConnectionAccessMetadata { Callers = callers });
        await handler.UpdatedAsync(new UpdatedContext<McpConnection>(connection), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(recorded, sink.Changes.Count > 0);
    }

    /// <summary>
    /// Verifies that the first rule of a tool instance is recorded, also when only its kind differs from the default: the
    /// kind decides whether a call asks for approval.
    /// </summary>
    [Fact]
    public async Task TheFirstRuleOfAToolInstance_IsRecorded_WhenItSetsOnlyTheKind()
    {
        // Arrange
        var (recorder, sink) = CreateRecorder();
        var handler = new AIToolInstanceAccessChangeHandler(recorder);
        var instance = new AIToolInstance { ItemId = "i1", Name = "refunds" };

        // Act
        await handler.LoadedAsync(new LoadedContext<AIToolInstance>(instance), TestContext.Current.CancellationToken);
        instance.Put(new AIToolInstanceAccessMetadata { Kind = AIToolKind.Write });
        await handler.UpdatedAsync(new UpdatedContext<AIToolInstance>(instance), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(AIToolAccessChangeTypes.Added, Assert.Single(sink.Changes).Change);
    }

    /// <summary>
    /// Verifies that an A2A connection's rule opened to anyone is recorded as a loosening.
    /// </summary>
    [Fact]
    public async Task AnA2AConnectionOpenedToAnyone_IsALoosening()
    {
        // Arrange
        var (recorder, sink) = CreateRecorder();
        var handler = new A2AConnectionAccessChangeHandler(recorder);
        var connection = new A2AConnection { ItemId = "c2", DisplayText = "Partner" };

        // Act
        await handler.LoadedAsync(new LoadedContext<A2AConnection>(connection), TestContext.Current.CancellationToken);
        connection.Put(new A2AConnectionAccessMetadata { Callers = AIToolCallers.Anyone });
        await handler.UpdatedAsync(new UpdatedContext<A2AConnection>(connection), TestContext.Current.CancellationToken);

        // Assert
        var change = Assert.Single(sink.Changes);
        Assert.True(change.Loosened);
        Assert.Equal(AIToolAccessChangeTypes.Added, change.Change);
    }

    /// <summary>
    /// Verifies that an API key given another role is a loosening, and its removal is recorded.
    /// </summary>
    [Fact]
    public async Task AnApiKeyGivenARole_IsALoosening_AndItsDeletionIsRecorded()
    {
        // Arrange
        var (recorder, sink) = CreateRecorder();
        var key = new AIApiKey { ItemId = "k1", Name = "bot", Roles = ["Editor"], Scopes = ["profiles"] };

        // Act
        recorder.Read(AIApiKeyAccessSettings.ResourceType, key.ItemId, AIApiKeyAccessSettings.Get(key));
        key.Roles = ["Editor", "Publisher"];
        await recorder.SavedAsync(AIApiKeyAccessSettings.ResourceType, key.ItemId, key.Name, AIApiKeyAccessSettings.Get(key), created: false, TestContext.Current.CancellationToken);
        var roleChange = Assert.Single(sink.Changes);
        sink.Changes.Clear();
        await recorder.RemovedAsync(AIApiKeyAccessSettings.ResourceType, key.ItemId, key.Name, AIApiKeyAccessSettings.Get(key), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("roles", roleChange.Setting);
        Assert.True(roleChange.Loosened);
        Assert.NotEmpty(sink.Changes);
        Assert.All(sink.Changes, change => Assert.Equal(AIToolAccessChangeTypes.Removed, change.Change));
    }

    /// <summary>
    /// Verifies that turning on WebMCP's "expose all tools" is recorded as a loosening of the settings once the action has
    /// run, and that nothing is recorded when the form is not valid, even when another editor of the form reports its
    /// error after this one recorded, since the settings are then not saved.
    /// </summary>
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public async Task ExposingAllWebMcpTools_IsALoosening_RecordedOnlyWhenTheFormIsSaved(bool valid, bool laterEditorFails)
    {
        // Arrange
        var (recorder, sink) = CreateRecorder();
        var accessor = new HttpContextAccessor
        {
            HttpContext = new DefaultHttpContext
            {
                User = _editor,
                RequestServices = new ServiceCollection().AddSingleton(recorder).BuildServiceProvider(),
            },
        };
        var modelState = new ModelStateDictionary();

        if (!valid)
        {
            modelState.AddModelError("x", "Invalid.");
        }

        var before = WebMcpSettingsDisplayDriver.GetAccessSettings(new WebMcpSettings { Tools = ["lookup"] });
        var after = WebMcpSettingsDisplayDriver.GetAccessSettings(new WebMcpSettings { Tools = ["lookup"], ExposeAllTools = true });

        // Act
        await AIToolAccessSettingsChanges.RecordAsync(accessor, AIToolAccessSettingsChanges.SettingsResourceType, "WebMcp", "WebMCP", before, after, modelState);
        var recordedBeforeTheActionRan = sink.Changes.Count;

        if (laterEditorFails)
        {
            modelState.AddModelError("hosts", "An audience is required.");
        }

        await recorder.FlushAsync(saved: true, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(0, recordedBeforeTheActionRan);

        if (valid && !laterEditorFails)
        {
            var change = Assert.Single(sink.Changes);
            Assert.Equal("expose all tools", change.Setting);
            Assert.True(change.Loosened);
        }
        else
        {
            Assert.Empty(sink.Changes);
        }
    }

    /// <summary>
    /// Verifies that the action filter writes the changes a form's editors kept once the action has run and the form is
    /// valid, and none when the action failed, answered with an error, or the form is not valid.
    /// </summary>
    [Theory]
    [InlineData(false, true, null, 1)]
    [InlineData(false, true, 200, 1)]
    [InlineData(false, true, 409, 0)]
    [InlineData(true, true, null, 0)]
    [InlineData(false, false, null, 0)]
    public async Task TheFlushFilter_WritesTheKeptChanges_OnlyWhenTheActionSavedTheForm(bool actionThrows, bool formIsValid, int? statusCode, int expected)
    {
        // Arrange
        var sink = new CapturingSink();
        var httpContext = new DefaultHttpContext { User = _editor };
        var recorder = new AIToolAccessChangeRecorder(sink, new HttpContextAccessor { HttpContext = httpContext }, new ServiceCollection().BuildServiceProvider(), NullLogger<AIToolAccessChangeRecorder>.Instance);
        using var services = new ServiceCollection().AddSingleton(recorder).BuildServiceProvider();
        httpContext.RequestServices = services;
        var actionContext = new ActionContext(httpContext, new RouteData(), new ActionDescriptor());
        var executing = new ActionExecutingContext(actionContext, [], new Dictionary<string, object>(), controller: null);

        // Act
        await new AIToolAccessChangeFlushFilter().OnActionExecutionAsync(executing, () =>
        {
            recorder.Defer(cancellationToken => recorder.RecordAsync(new AIToolAccessChangeRecord { Setting = "tools" }, cancellationToken), actionContext.ModelState);

            if (!formIsValid)
            {
                actionContext.ModelState.AddModelError("hosts", "An audience is required.");
            }

            return Task.FromResult(new ActionExecutedContext(actionContext, [], controller: null)
            {
                Exception = actionThrows ? new InvalidOperationException("The settings could not be saved.") : null,
                Result = statusCode is null ? null : new ObjectResult("answer") { StatusCode = statusCode },
            });
        });

        // Assert
        Assert.Equal(expected, sink.Changes.Count);
    }

    /// <summary>
    /// Verifies which expiry changes let more in: moving it later or removing it does; a first expiry or an earlier one
    /// does not.
    /// </summary>
    [Theory]
    [InlineData(10, 20, true)]
    [InlineData(10, null, true)]
    [InlineData(null, 10, false)]
    [InlineData(20, 10, false)]
    public async Task AnExpiryMovedLaterOrRemoved_LetsMoreIn(int? beforeDays, int? afterDays, bool loosened)
    {
        // Arrange
        var (recorder, sink) = CreateRecorder();
        var now = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        var before = new AIApiKey { ItemId = "key-1", Name = "Reporting", ExpiresUtc = beforeDays is { } b ? now.AddDays(b) : null };
        var after = new AIApiKey { ItemId = "key-1", Name = "Reporting", ExpiresUtc = afterDays is { } a ? now.AddDays(a) : null };

        // Act
        await recorder.ChangedAsync(AIApiKeyAccessSettings.ResourceType, "key-1", "Reporting", AIApiKeyAccessSettings.Get(before), AIApiKeyAccessSettings.Get(after), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(loosened, Assert.Single(sink.Changes, change => change.Setting == "expires").Loosened);
    }

    /// <summary>
    /// Verifies which changes of a list that restricts only when it has entries (allowed hosts, where none means no Host
    /// check) let more in: clearing it or adding a host to it does; a first host does not.
    /// </summary>
    [Theory]
    [InlineData("a.example", "", true)]
    [InlineData("a.example", "a.example,b.example", true)]
    [InlineData("", "a.example", false)]
    [InlineData("a.example,b.example", "a.example", false)]
    public async Task ClearingTheAllowedHosts_LetsMoreIn_AndAFirstHostDoesNot(string before, string after, bool loosened)
    {
        // Arrange
        var (recorder, sink) = CreateRecorder();

        // Act
        await recorder.ChangedAsync(
            AIToolAccessSettingsChanges.SettingsResourceType,
            "McpServerHost",
            "MCP server host",
            McpServerHostSettingsDisplayDriver.GetAccessSettings(new McpServerSettings { AllowedHosts = before.Split(',', StringSplitOptions.RemoveEmptyEntries) }),
            McpServerHostSettingsDisplayDriver.GetAccessSettings(new McpServerSettings { AllowedHosts = after.Split(',', StringSplitOptions.RemoveEmptyEntries) }),
            TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(loosened, Assert.Single(sink.Changes, change => change.Setting == "allowed hosts").Loosened);
    }

    /// <summary>
    /// Verifies that a recipe's Settings step that changes the agents the A2A host exposes is recorded as the settings page
    /// records it, and that a step that does not set those settings records nothing.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ARecipeThatChangesTheSettings_IsRecordedAsTheSettingsPageRecordsIt(bool stepSetsTheSettings)
    {
        // Arrange
        var sink = new CapturingSink();

        // Loaded to be changed, as LoadSiteSettingsAsync returns it: a read-only site remembers the settings it read.
        var site = new SiteSettings { IsReadOnly = false };
        site.Put(new A2AHostSettings { Agents = ["support"] });
        var siteService = new Mock<ISiteService>();
        siteService.Setup(s => s.LoadSiteSettingsAsync()).ReturnsAsync(site);
        using var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IHttpContextAccessor>(new HttpContextAccessor())
            .AddSingleton<IAIToolAccessChangeSink>(sink)
            .AddScoped<AIToolAccessChangeRecorder>()
            .AddSingleton(siteService.Object)
            .AddAIToolAccessSettingsRecipeEvents<A2AHostSettings>("A2AHost", "A2A host", settings => AIToolAccessSettingsChanges.Build(
                ("expose all agents", AIToolAccessSettingsChanges.ForSwitch(settings.ExposeAllAgents)),
                ("agents", AIToolAccessSettingsChanges.ForList(settings.Agents))))
            .BuildServiceProvider();
        var events = Assert.Single(services.GetServices<IRecipeEventHandler>());
        var step = new RecipeExecutionContext
        {
            Name = "Settings",
            Step = stepSetsTheSettings
                ? new JsonObject { ["name"] = "Settings", [nameof(A2AHostSettings)] = new JsonObject() }
                : new JsonObject { ["name"] = "Settings", ["OtherSettings"] = new JsonObject() },
        };
        var shellScope = new ShellScope(new ShellContext { ServiceProvider = services });

        // Act
        await shellScope.UsingServiceScopeAsync(async _ =>
        {
            await events.RecipeStepExecutingAsync(step);
            site.Put(new A2AHostSettings { ExposeAllAgents = true, Agents = ["support"] });
            await events.RecipeStepExecutedAsync(step);
        });

        // Assert
        if (stepSetsTheSettings)
        {
            var change = Assert.Single(sink.Changes);
            Assert.Equal("expose all agents", change.Setting);
            Assert.Equal("A2AHost", change.ResourceId);
            Assert.True(change.Loosened);
        }
        else
        {
            Assert.Empty(sink.Changes);
        }
    }

    /// <summary>
    /// Verifies that moving a rule from signed-in users to a permission is recorded as letting more in when visitors hold
    /// the permission, and not when they don't.
    /// </summary>
    [Theory]
    [InlineData("ViewTestPages", true)]
    [InlineData("ManageTestOrders", false)]
    public async Task ARuleMovedToAPermission_LetsMoreIn_WhenVisitorsHoldIt(string permission, bool loosened)
    {
        // Arrange
        var (recorder, sink) = CreateRecorder();

        static Dictionary<string, AIToolAccessSnapshot> Rule(AIToolCallers callers, params string[] permissions)
        {
            var level = new AIToolAccessLevel(callers, AIToolKind.Read, false, permissions);

            return new() { [AIToolAccessSnapshots.Rule] = new AIToolAccessSnapshot { Value = level.Callers.ToString(), Level = level } };
        }

        // Act
        await recorder.ChangedAsync("ToolInstance", "i1", "refunds", Rule(AIToolCallers.SignedInUsers), Rule(AIToolCallers.Permissions, permission), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(loosened, Assert.Single(sink.Changes).Loosened);
    }

    /// <summary>
    /// Verifies that a sink that fails does not fail the save.
    /// </summary>
    [Fact]
    public async Task ASinkThatFails_DoesNotFailTheSave()
    {
        // Arrange
        var sink = new Mock<IAIToolAccessChangeSink>();
        sink.Setup(s => s.RecordAsync(It.IsAny<AIToolAccessChangeRecord>(), It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("down"));
        var recorder = new AIToolAccessChangeRecorder(sink.Object, new HttpContextAccessor(), new ServiceCollection().BuildServiceProvider(), NullLogger<AIToolAccessChangeRecorder>.Instance);

        // Act
        var exception = await Record.ExceptionAsync(() => recorder.RecordAsync(new AIToolAccessChangeRecord { ResourceType = "ToolInstance" }, TestContext.Current.CancellationToken));

        // Assert
        Assert.Null(exception);
    }

    /// <summary>
    /// Verifies that the Audit Trail records a change as its own event, with an ID that fits the correlation column.
    /// </summary>
    [Fact]
    public async Task TheAuditTrailSink_RecordsTheChangeEvent_WithAnIdThatFits()
    {
        // Arrange
        AuditTrailContext<AIToolAccessChangeData> recorded = null;
        var manager = new Mock<IAuditTrailManager>();
        manager.Setup(m => m.RecordEventAsync(It.IsAny<AuditTrailContext<AIToolAccessChangeData>>()))
            .Callback((AuditTrailContext<AIToolAccessChangeData> context) => recorded = context)
            .Returns(Task.CompletedTask);
        var sink = new AuditTrailAIToolAccessChangeSink(new LoggingAIToolAccessChangeSink(NullLogger<LoggingAIToolAccessChangeSink>.Instance), manager.Object);

        // Act
        await sink.RecordAsync(new AIToolAccessChangeRecord { ResourceType = "Settings", ResourceId = "McpServerHostSettingsThatIsLong", Setting = "expose all prompts", Loosened = true, ChangedById = "u1", ChangedBy = "ana" }, TestContext.Current.CancellationToken);

        // Assert
        Assert.NotNull(recorded);
        Assert.Equal(AIToolsAuditTrailEvents.AccessChanged, recorded.Name);
        Assert.Null(recorded.CorrelationId);
        Assert.True(recorded.AuditTrailEventItem.Loosened);
        Assert.Equal("ana", recorded.UserName);
    }

    /// <summary>
    /// Verifies that a remote tool accepted on the MCP Tools page, which CrestApps.Core records from its pin service,
    /// reaches the Audit Trail with the connection, the tool and who accepted it.
    /// </summary>
    [Fact]
    public async Task AnMcpToolAcceptedByCore_ReachesTheAuditTrail_WithWhoAcceptedIt()
    {
        // Arrange
        AuditTrailContext<AIToolAccessChangeData> recorded = null;
        var manager = new Mock<IAuditTrailManager>();
        manager.Setup(m => m.RecordEventAsync(It.IsAny<AuditTrailContext<AIToolAccessChangeData>>()))
            .Callback((AuditTrailContext<AIToolAccessChangeData> context) => recorded = context)
            .Returns(Task.CompletedTask);
        var sink = new AuditTrailAIToolAccessChangeSink(new LoggingAIToolAccessChangeSink(NullLogger<LoggingAIToolAccessChangeSink>.Instance), manager.Object);

        // Act
        await sink.RecordAsync(new AIToolAccessChangeRecord
        {
            ResourceType = AIToolAccessChangeTypes.McpToolPin,
            ResourceId = "conn1",
            ResourceName = "refund",
            Change = AIToolAccessChangeTypes.Accepted,
            After = "h2",
            Loosened = true,
            ChangedBy = "ana",
            ChangedById = "u1",
        }, TestContext.Current.CancellationToken);

        // Assert
        Assert.NotNull(recorded);
        Assert.Equal(AIToolsAuditTrailEvents.AccessChanged, recorded.Name);
        Assert.Equal("conn1", recorded.CorrelationId);
        Assert.Equal("ana", recorded.UserName);
        Assert.Equal("u1", recorded.UserId);
        Assert.Equal(AIToolAccessChangeTypes.Accepted, recorded.AuditTrailEventItem.Action);
        Assert.Equal("refund", recorded.AuditTrailEventItem.ResourceName);
        Assert.True(recorded.AuditTrailEventItem.Loosened);
    }

    /// <summary>
    /// Verifies that every record type whose access is recorded has its handler registered, and the Audit Trail startup
    /// replaces the sink.
    /// </summary>
    [Fact]
    public void TheHandlersAndTheAuditTrailSink_AreRegistered()
    {
        // Arrange
        var auditTrail = new ServiceCollection();

        // Act
        new AIToolsAuditTrailStartup().ConfigureServices(auditTrail);

        // Assert
        var sink = Assert.Single(auditTrail, descriptor => descriptor.ServiceType == typeof(IAIToolAccessChangeSink));
        Assert.Equal(typeof(AuditTrailAIToolAccessChangeSink), sink.ImplementationType);
        Assert.Contains(auditTrail, descriptor => descriptor.ServiceType == typeof(LoggingAIToolAccessChangeSink));

        var source = File.ReadAllText(Path.Combine(ProjectReferenceRulesTests.FindRepositoryRoot(), "src", "Core", "CrestApps.OrchardCore.AI.Core", "ServiceCollectionExtensions.cs"));
        Assert.Contains("ICatalogEntryHandler<AIProfile>, AIProfileAccessChangeHandler", source, StringComparison.Ordinal);
        Assert.Contains("ICatalogEntryHandler<AIToolInstance>, AIToolInstanceAccessChangeHandler", source, StringComparison.Ordinal);
        Assert.Contains("IAIToolAccessChangeSink", source, StringComparison.Ordinal);

        var mcp = File.ReadAllText(Path.Combine(ProjectReferenceRulesTests.FindRepositoryRoot(), "src", "Modules", "CrestApps.OrchardCore.AI.Mcp", "Startup.cs"));
        Assert.Contains("ICatalogEntryHandler<McpConnection>, McpConnectionAccessChangeHandler", mcp, StringComparison.Ordinal);
        Assert.Contains("ICatalogEntryHandler<McpPrompt>, McpPromptAccessChangeHandler", mcp, StringComparison.Ordinal);
        Assert.Contains("ICatalogEntryHandler<McpResource>, McpResourceAccessChangeHandler", mcp, StringComparison.Ordinal);

        var a2a = File.ReadAllText(Path.Combine(ProjectReferenceRulesTests.FindRepositoryRoot(), "src", "Modules", "CrestApps.OrchardCore.AI.A2A", "Startup.cs"));
        Assert.Contains("ICatalogEntryHandler<A2AConnection>, A2AConnectionAccessChangeHandler", a2a, StringComparison.Ordinal);
    }

    private static (AIToolAccessChangeRecorder Recorder, CapturingSink Sink) CreateRecorder()
    {
        var sink = new CapturingSink();

        // Every HttpContextAccessor shares one current request, so the editor's own is set first.
        var services = new ServiceCollection().AddSingleton(AIToolAccessRuleEditorTestFactory.Create()).BuildServiceProvider();
        var accessor = new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = _editor } };

        return (new AIToolAccessChangeRecorder(sink, accessor, services, NullLogger<AIToolAccessChangeRecorder>.Instance), sink);
    }

    private sealed class CapturingSink : IAIToolAccessChangeSink
    {
        public List<AIToolAccessChangeRecord> Changes { get; } = [];

        public Task RecordAsync(AIToolAccessChangeRecord change, CancellationToken cancellationToken = default)
        {
            Changes.Add(change);

            return Task.CompletedTask;
        }
    }
}
