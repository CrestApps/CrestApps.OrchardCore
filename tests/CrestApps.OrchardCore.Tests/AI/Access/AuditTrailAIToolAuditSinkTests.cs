using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI;
using CrestApps.OrchardCore.AI.AuditTrail;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.AuditTrail.Services;
using OrchardCore.AuditTrail.Services.Models;

namespace CrestApps.OrchardCore.Tests.AI.Access;

/// <summary>
/// With the Audit Trail on, AI tool calls, refusals and the tools not offered are written to it under "AI tools", and
/// argument values only when they are logged.
/// </summary>
public sealed class AuditTrailAIToolAuditSinkTests
{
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
