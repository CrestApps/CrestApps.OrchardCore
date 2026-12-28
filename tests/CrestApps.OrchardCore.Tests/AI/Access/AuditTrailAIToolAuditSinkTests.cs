using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI;
using CrestApps.OrchardCore.AI.AuditTrail;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.AuditTrail.Models;
using OrchardCore.AuditTrail.Services;
using OrchardCore.AuditTrail.Services.Models;
using OrchardCore.Entities;

namespace CrestApps.OrchardCore.Tests.AI.Access;

/// <summary>
/// With the Audit Trail on, AI tool calls, refusals and the tools not offered are written to it under "AI tools", and
/// argument values only when they are logged.
/// </summary>
public sealed class AuditTrailAIToolAuditSinkTests
{
    /// <summary>
    /// Verifies that every value the sink writes to an Audit Trail index column fits it: a longer value fails the commit on
    /// SQL Server, PostgreSQL and strict MySQL, which loses the record and rolls the request back. The tool name, which
    /// is often longer than the correlation column, stays in the event's data.
    /// </summary>
    [Theory]
    [InlineData(AIToolAuditOutcome.Succeeded)]
    [InlineData(AIToolAuditOutcome.Denied)]
    [InlineData(AIToolAuditOutcome.NotOffered)]
    public async Task EveryIndexedValue_FitsItsColumn_WhateverTheToolOrCallerName(AIToolAuditOutcome outcome)
    {
        // Arrange
        AuditTrailContext<AIToolAuditData> recorded = null;
        var manager = new Mock<IAuditTrailManager>();
        manager.Setup(m => m.RecordEventAsync(It.IsAny<AuditTrailContext<AIToolAuditData>>()))
            .Callback((AuditTrailContext<AIToolAuditData> context) => recorded = context)
            .Returns(Task.CompletedTask);
        var sink = CreateSink(manager.Object, logArgumentValues: false);
        var toolName = "applyContentTypeDefinitionFromRecipe_" + new string('x', 40);
        var record = new AIToolAuditRecord
        {
            ToolName = toolName,
            Outcome = outcome,
            CallerName = new string('k', 400),
            ProfileId = "4qvfxa2713s9xvfr429v3a4vc5",
            Path = "mcp_server_path_that_is_long",
        };

        // Act
        await sink.RecordAsync(record, TestContext.Current.CancellationToken);

        // Assert
        Assert.NotNull(recorded);
        Assert.Equal("4qvfxa2713s9xvfr429v3a4vc5", recorded.CorrelationId);
        Assert.True(recorded.UserName.Length <= AuditTrailAIToolAuditSink.MaxUserNameLength);
        Assert.True(recorded.Name.Length <= 64);
        Assert.True(recorded.Category.Length <= 64);
        Assert.Equal(toolName, recorded.AuditTrailEventItem.ToolName);
    }

    /// <summary>
    /// Verifies that no id is used as the correlation id when none fits the column.
    /// </summary>
    [Fact]
    public void TheCorrelationId_IsNullWhenNoIdFits()
    {
        // Act
        var id = AuditTrailAIToolAuditSink.GetCorrelationId(new AIToolAuditRecord { ToolName = "t", ProfileId = new string('p', 27), SessionId = null });

        // Assert
        Assert.Null(id);
    }

    [Theory]
    [InlineData(AIToolAuditOutcome.Succeeded, AIToolsAuditTrailEvents.Called)]
    [InlineData(AIToolAuditOutcome.Failed, AIToolsAuditTrailEvents.Failed)]
    [InlineData(AIToolAuditOutcome.Denied, AIToolsAuditTrailEvents.Refused)]
    [InlineData(AIToolAuditOutcome.NotOffered, AIToolsAuditTrailEvents.NotOffered)]
    public async Task EachOutcome_IsItsOwnEvent(AIToolAuditOutcome outcome, string expectedEvent)
    {
        // Arrange
        AuditTrailContext<AIToolAuditData> recorded = null;
        var manager = new Mock<IAuditTrailManager>();
        manager.Setup(m => m.RecordEventAsync(It.IsAny<AuditTrailContext<AIToolAuditData>>()))
            .Callback((AuditTrailContext<AIToolAuditData> context) => recorded = context)
            .Returns(Task.CompletedTask);

        var sink = CreateSink(manager.Object, logArgumentValues: false);

        // Act
        await sink.RecordAsync(new AIToolAuditRecord { ToolName = "refundOrder", Outcome = outcome, CallerName = "alice", ProfileId = "p1" }, TestContext.Current.CancellationToken);

        // Assert
        Assert.NotNull(recorded);
        Assert.Equal(expectedEvent, recorded.Name);
        Assert.Equal(AIToolsAuditTrailEvents.CategoryName, recorded.Category);
        Assert.Equal("alice", recorded.UserName);
    }

    [Theory]
    [InlineData(AIToolCallerTrust.User, "alice", "alice", "u1")]
    [InlineData(AIToolCallerTrust.User, "bob", "alice", null)]
    [InlineData(AIToolCallerTrust.Service, "alice", "alice", null)]
    [InlineData(AIToolCallerTrust.Visitor, null, "alice", null)]
    public void TheUserId_IsTheRequestsUserOnlyWhenTheGatedCallerIsThatUser(AIToolCallerTrust trust, string callerName, string requestUserName, string expectedUserId)
    {
        // Arrange
        var requestUser = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.Name, requestUserName), new Claim(ClaimTypes.NameIdentifier, "u1")],
            "test"));
        var record = new AIToolAuditRecord { ToolName = "refundOrder", CallerTrust = trust, CallerName = callerName };

        // Act
        var userId = AuditTrailAIToolAuditSink.GetUserId(record, requestUser);

        // Assert
        Assert.Equal(expectedUserId, userId);
        Assert.Equal(trust.ToString(), AuditTrailAIToolAuditSink.CreateData(record, withArgumentValues: false).CallerTrust);
    }

    [Theory]
    [InlineData("crestapps_api_key", "k1")]
    [InlineData("crestapps_host_api_key", "k1")]
    [InlineData("oc:entyp", "application")]
    public async Task AKeyOrAnApplication_IsRecordedAsAServiceCaller(string claimType, string claimValue)
    {
        // Arrange: CrestApps.Core recorded the caller the user accessor holds as a user.
        AuditTrailContext<AIToolAuditData> recorded = null;
        var manager = new Mock<IAuditTrailManager>();
        manager.Setup(m => m.RecordEventAsync(It.IsAny<AuditTrailContext<AIToolAuditData>>()))
            .Callback((AuditTrailContext<AIToolAuditData> context) => recorded = context)
            .Returns(Task.CompletedTask);
        var caller = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.Name, "crm-sync"), new Claim(ClaimTypes.NameIdentifier, "u1"), new Claim(claimType, claimValue)],
            "test"));
        var record = new AIToolAuditRecord { ToolName = "refundOrder", CallerTrust = AIToolCallerTrust.User, CallerName = "crm-sync" };
        var sink = CreateSink(manager.Object, logArgumentValues: false, caller);

        // Act
        await sink.RecordAsync(record, TestContext.Current.CancellationToken);

        // Assert: a service, so no user id is linked to the event either.
        Assert.Equal(AIToolCallerTrust.Service, record.CallerTrust);
        Assert.Equal(nameof(AIToolCallerTrust.Service), recorded.AuditTrailEventItem.CallerTrust);
        Assert.Null(recorded.UserId);
    }

    [Fact]
    public void APerson_StaysAUserCaller_AndAnotherPrincipalIsNotReadAsTheCaller()
    {
        // Arrange
        var person = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "alice")], "test"));
        var key = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "bob"), new Claim("crestapps_api_key", "k1")], "test"));
        var record = new AIToolAuditRecord { ToolName = "refundOrder", CallerTrust = AIToolCallerTrust.User, CallerName = "alice" };

        // Act & Assert
        Assert.Equal(AIToolCallerTrust.User, AuditTrailAIToolAuditSink.GetCallerTrust(record, person));
        Assert.Equal(AIToolCallerTrust.User, AuditTrailAIToolAuditSink.GetCallerTrust(record, key));
        Assert.Equal(AIToolCallerTrust.User, AuditTrailAIToolAuditSink.GetCallerTrust(record, null));
    }

    [Fact]
    public void ArgumentValues_AreKeptOnlyWhenLogged()
    {
        // Arrange
        var record = new AIToolAuditRecord
        {
            ToolName = "refundOrder",
            Arguments = new Dictionary<string, string> { ["orderId"] = "42", ["apiKey"] = "[redacted]" },
        };

        // Act
        var withoutValues = AuditTrailAIToolAuditSink.CreateData(record, withArgumentValues: false);
        var withValues = AuditTrailAIToolAuditSink.CreateData(record, withArgumentValues: true);

        // Assert
        Assert.Equal(["orderId", "apiKey"], withoutValues.ArgumentNames);
        Assert.Null(withoutValues.Arguments);
        Assert.Equal("42", withValues.Arguments["orderId"]);
    }

    /// <summary>
    /// Verifies that what CrestApps.Core records about who let a call run, the call, the caller, the trace and why each
    /// tool was left out is kept in the Audit Trail, and that only a person's id is stored as the user id.
    /// </summary>
    [Fact]
    public void TheApprovalTheCallerAndTheTrace_AreKept_AndOnlyAPersonHasAUserId()
    {
        // Arrange
        var person = new AIToolAuditRecord
        {
            ToolName = "refundOrder",
            Outcome = AIToolAuditOutcome.Denied,
            Reason = "rejected",
            CallerTrust = AIToolCallerTrust.User,
            CallerName = "ana",
            CallerId = "u1",
            Approval = AIToolApproval.Person,
            Approver = "ana",
            CallId = "call_1",
            TraceId = "trace-1",
            Path = AIToolCallPath.Agent,
            EntryPath = AIToolCallPath.Mcp,
        };
        var application = new AIToolAuditRecord { CallerTrust = AIToolCallerTrust.Service, CallerName = "billing-app", CallerId = "client-1" };
        var listing = new AIToolAuditRecord
        {
            Outcome = AIToolAuditOutcome.NotOffered,
            DeniedTools = ["refundOrder"],
            DeniedToolReasons = new Dictionary<string, string> { ["refundOrder"] = "not_allowed" },
            DeniedToolCount = 101,
        };

        // Act
        var data = AuditTrailAIToolAuditSink.CreateData(person, withArgumentValues: false);
        var denied = AuditTrailAIToolAuditSink.CreateData(listing, withArgumentValues: false);

        // Assert
        Assert.Equal(nameof(AIToolApproval.Person), data.Approval);
        Assert.Equal("ana", data.Approver);
        Assert.Equal("call_1", data.CallId);
        Assert.Equal("u1", data.CallerId);
        Assert.Equal("trace-1", data.TraceId);
        Assert.Equal(AIToolCallPath.Mcp, data.EntryPath);
        Assert.Equal("not_allowed", denied.DeniedToolReasons["refundOrder"]);
        Assert.Equal(101, denied.DeniedToolCount);
        Assert.Equal("u1", AuditTrailAIToolAuditSink.GetUserId(person, requestUser: null));
        Assert.Null(AuditTrailAIToolAuditSink.GetUserId(application, requestUser: null));
    }

    /// <summary>
    /// Verifies that the Audit Trail shows what an AI tools event recorded, a call or an access change, and nothing for
    /// an event of another category.
    /// </summary>
    [Fact]
    public async Task TheAuditTrail_ShowsWhatAnAIToolsEventRecorded()
    {
        // Arrange
        var driver = new AIToolsAuditTrailEventDisplayDriver(new PassThroughStringLocalizer<AIToolsAuditTrailEventDisplayDriver>());
        var call = new AuditTrailEvent { Category = AIToolsAuditTrailEvents.CategoryName };
        call.Put(new AIToolAuditData { ToolName = "refundOrder", Outcome = nameof(AIToolAuditOutcome.Denied), Reason = "call_access" });
        var change = new AuditTrailEvent { Category = AIToolsAuditTrailEvents.CategoryName };
        change.Put(new AIToolAccessChangeData { ResourceType = "AIToolInstance", ResourceName = "docs", Setting = "rule", Action = "changed", Before = "{\"Callers\":\"Permissions\"}", After = "{\"Callers\":\"SignedInUsers\"}", Loosened = true });
        var other = new AuditTrailEvent { Category = "Content" };
        other.Put(new AIToolAuditData { ToolName = "refundOrder" });

        // Act
        var calls = await DisplayResultModels.BuildAsync<AIToolAuditEventViewModel>(driver.Display(call, null));
        var changes = await DisplayResultModels.BuildAsync<AIToolAccessChangeEventViewModel>(driver.Display(change, null));

        // Assert
        Assert.Equal(2, calls.Count);
        Assert.All(calls, model => Assert.Equal("call_access", model.Data.Reason));
        Assert.Equal(2, changes.Count);
        Assert.All(changes, model => Assert.True(model.Data.Loosened));
        Assert.Null(driver.Display(other, null));
    }

    [Fact]
    public void TheStartup_ReplacesTheSink_AndKeepsTheLoggingSink()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddSingleton<IAIToolAuditSink, LoggingAIToolAuditSink>();

        // Act
        new AIToolsAuditTrailStartup().ConfigureServices(services);

        // Assert
        var sink = Assert.Single(services, descriptor => descriptor.ServiceType == typeof(IAIToolAuditSink));
        Assert.Equal(typeof(AuditTrailAIToolAuditSink), sink.ImplementationType);
        Assert.Equal(ServiceLifetime.Scoped, sink.Lifetime);
        Assert.Contains(services, descriptor => descriptor.ServiceType == typeof(LoggingAIToolAuditSink));
        Assert.Contains(services, descriptor => descriptor.ServiceType == typeof(IConfigureOptions<AuditTrailOptions>) && descriptor.ImplementationType == typeof(AIToolsAuditTrailEvents));
    }

    private static AuditTrailAIToolAuditSink CreateSink(IAuditTrailManager manager, bool logArgumentValues, ClaimsPrincipal caller = null)
    {
        var options = new Mock<IOptionsMonitor<AIToolAuditOptions>>();
        options.Setup(o => o.CurrentValue).Returns(new AIToolAuditOptions { LogArgumentValues = logArgumentValues });
        var httpContextAccessor = new HttpContextAccessor
        {
            HttpContext = caller is null ? null : new DefaultHttpContext { User = caller },
        };
        var services = new ServiceCollection()
            .AddSingleton<IHttpContextAccessor>(httpContextAccessor)
            .BuildServiceProvider();

        return new AuditTrailAIToolAuditSink(
            new LoggingAIToolAuditSink(NullLogger<LoggingAIToolAuditSink>.Instance, options.Object),
            manager,
            httpContextAccessor,
            options.Object,
            services);
    }
}
