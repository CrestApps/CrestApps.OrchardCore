using System.Security.Claims;
using CrestApps.Core;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Security;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.A2A.Models;
using CrestApps.OrchardCore.AI.A2A.Services;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.Tests.Agent;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Entities;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.AI.A2A;

/// <summary>
/// The A2A host follows each agent's own <c>Who may use it</c> rule, as the MCP server does: an agent for signed-in users
/// is not found for a visitor or an application, even when the Anonymous role may query every profile, and every run is
/// checked by the access gate and audited under the A2A path.
/// </summary>
public sealed class A2AHostAgentAccessTests
{
    private static readonly AIProfile _staff = CreateAgent("staff", AIToolCallers.SignedInUsers);
    private static readonly AIProfile _faq = CreateAgent("faq", AIToolCallers.Anyone);

    [Theory]
    [InlineData("visitor")]
    [InlineData("application")]
    public async Task ACallerWhoIsNotSignedIn_NamingAnAgentForSignedInUsers_IsNotFound_AndAudited(string caller)
    {
        // Arrange: every caller may query every profile, as when the Anonymous role is granted QueryAnyAIProfile.
        var sink = new RecordingAuditSink();
        using var services = CreateServices(sink);
        var principal = Principal(caller);

        // Act
        var listed = await A2AExposedAgents.GetAsync(services, principal, TestContext.Current.CancellationToken);
        var (profile, error) = await A2AExposedAgents.ResolveAsync(services, principal, "staff", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["faq"], listed.Select(agent => agent.Name));
        Assert.Null(profile);
        Assert.Equal(A2AExposedAgents.NotFoundMessage, error);

        var record = Assert.Single(sink.Records);
        Assert.Equal("staff", record.ToolName);
        Assert.Equal(AIToolAccessSubjectType.AgentProfile, record.SubjectType);
        Assert.Equal(AIToolAuditOutcome.Denied, record.Outcome);
        Assert.Equal("not_offered", record.Reason);
        Assert.Equal(AIToolCallPath.A2A, record.Path);
    }

    [Fact]
    public async Task ANameNoAgentHas_IsNotFound_AndNotAudited()
    {
        // Arrange
        var sink = new RecordingAuditSink();
        using var services = CreateServices(sink);

        // Act
        var (profile, error) = await A2AExposedAgents.ResolveAsync(services, Principal("visitor"), "made-up", TestContext.Current.CancellationToken);

        // Assert: the same answer as an agent the caller may not use.
        Assert.Null(profile);
        Assert.Equal(A2AExposedAgents.NotFoundMessage, error);
        Assert.Empty(sink.Records);
    }

    [Fact]
    public async Task AVisitor_RunningAnAgentForSignedInUsers_IsRefusedByTheCallCheck_AndAudited()
    {
        // Arrange
        var sink = new RecordingAuditSink();
        using var services = CreateServices(sink);
        var runs = 0;

        // Act
        var (ran, text) = await A2AExposedAgents.RunAsync(
            services,
            Principal("visitor"),
            _staff,
            _ =>
            {
                runs++;

                return Task.FromResult("answer");
            },
            TestContext.Current.CancellationToken);

        // Assert
        Assert.False(ran);
        Assert.Equal(0, runs);
        Assert.Equal(A2AExposedAgents.NotFoundMessage, text);

        var record = Assert.Single(sink.Records);
        Assert.Equal("staff", record.ToolName);
        Assert.Equal(AIToolAuditOutcome.Denied, record.Outcome);
        Assert.Equal("call_access", record.Reason);
        Assert.Equal(AIToolCallerTrust.Visitor, record.CallerTrust);
        Assert.Equal(AIToolCallPath.A2A, record.Path);
    }

    [Fact]
    public async Task ASignedInUser_RunsAnAgentForSignedInUsers_AndTheCallIsAudited()
    {
        // Arrange
        var sink = new RecordingAuditSink();
        using var services = CreateServices(sink);
        var user = Principal("user");

        // Act
        var listed = await A2AExposedAgents.GetAsync(services, user, TestContext.Current.CancellationToken);
        var (profile, error) = await A2AExposedAgents.ResolveAsync(services, user, "staff", TestContext.Current.CancellationToken);
        var (ran, text) = await A2AExposedAgents.RunAsync(services, user, profile, _ => Task.FromResult("answer"), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["staff", "faq"], listed.Select(agent => agent.Name));
        Assert.Same(_staff, profile);
        Assert.Null(error);
        Assert.True(ran);
        Assert.Equal("answer", text);

        var record = Assert.Single(sink.Records);
        Assert.Equal("staff", record.ToolName);
        Assert.Equal(AIToolAuditOutcome.Succeeded, record.Outcome);
        Assert.Equal(AIToolCallerTrust.User, record.CallerTrust);
        Assert.Equal(AgentToolTestContext.UserName, record.CallerName);
        Assert.Equal(AIToolCallPath.A2A, record.Path);
    }

    private static ServiceProvider CreateServices(RecordingAuditSink sink)
    {
        var site = new SiteSettings();
        site.Put(new A2AHostSettings { ExposeAllAgents = true });
        var siteService = new Mock<ISiteService>();
        siteService.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(site);

        var profiles = new Mock<IAIProfileManager>();
        profiles.Setup(manager => manager.GetAsync(AIProfileType.Agent, It.IsAny<CancellationToken>())).ReturnsAsync([_staff, _faq]);

        // The request's own user is someone else: the caller the A2A host authenticated is the one that counts.
        var httpContextAccessor = new HttpContextAccessor
        {
            HttpContext = new DefaultHttpContext(),
        };

        return new ServiceCollection()
            .AddLogging()
            .AddSingleton(siteService.Object)
            .AddSingleton(profiles.Object)
            .AddSingleton<IHttpContextAccessor>(httpContextAccessor)
            .AddSingleton<IUserAccessor>(provider => new UserAccessor(provider.GetRequiredService<IHttpContextAccessor>()))
            .AddSingleton<IAuthorizationService>(new FakeAuthorizationService((_, _) => true))
            .AddScoped<IAIToolAccessGate, OrchardCoreAIToolAccessGate>()
            .AddSingleton<IAIToolAuditSink>(sink)
            .BuildServiceProvider();
    }

    private static AIProfile CreateAgent(string name, AIToolCallers callers)
    {
        var agent = new AIProfile { ItemId = name, Name = name, Type = AIProfileType.Agent };
        agent.Put(new AIAgentAccessMetadata { Callers = callers });

        return agent;
    }

    private static ClaimsPrincipal Principal(string caller)
        => caller switch
        {
            "user" => new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, AgentToolTestContext.UserId),
                new Claim(ClaimTypes.Name, AgentToolTestContext.UserName),
            ], "Identity.Application")),
            "visitor" => new ClaimsPrincipal(new ClaimsIdentity()),

            // Orchard Core's OpenID server marks a client credentials token this way.
            "application" => new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim("oc:entyp", "application"),
                new Claim("sub", "reporting-client"),
            ], "OpenIddict.Validation.AspNetCore")),
            _ => throw new ArgumentOutOfRangeException(nameof(caller)),
        };

    private sealed class RecordingAuditSink : IAIToolAuditSink
    {
        public List<AIToolAuditRecord> Records { get; } = [];

        public Task RecordAsync(AIToolAuditRecord record, CancellationToken cancellationToken = default)
        {
            Records.Add(record);

            return Task.CompletedTask;
        }
    }
}
