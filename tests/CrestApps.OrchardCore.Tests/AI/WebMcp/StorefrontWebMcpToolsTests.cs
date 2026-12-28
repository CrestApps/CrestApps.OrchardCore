using System.Security.Claims;
using System.Text;
using System.Text.Json;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.AI.WebMcp.Models;
using CrestApps.Core.Security;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Core.Extensions;
using CrestApps.OrchardCore.AI.WebMcp.Endpoints;
using CrestApps.OrchardCore.AI.WebMcp.Models;
using CrestApps.OrchardCore.AI.WebMcp.Services;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace CrestApps.OrchardCore.Tests.AI.WebMcp;

/// <summary>
/// The storefront tools are the selected tools anyone may call. The server offers nothing else to
/// anyone who calls the storefront endpoints, and offers nothing while the setting is off.
/// </summary>
public sealed class StorefrontWebMcpToolsTests
{
    [Fact]
    public void MarkAIToolAnonymousSafe_DeclaresTheRule_WhicheverIsCalledFirst()
    {
        // Arrange
        var services = new ServiceCollection();

        // Act
#pragma warning disable CS0618 // The marking stays for modules that still call it.
        services.MarkAIToolAnonymousSafe(" safetool ");
        services.AddCoreAITool<SafeTool>(SafeTool.ToolName);
        services.AddCoreAITool<OtherSafeTool>(OtherSafeTool.ToolName);
        services.MarkAIToolAnonymousSafe(OtherSafeTool.ToolName);
#pragma warning restore CS0618
        services.AddCoreAITool<UnsafeTool>(UnsafeTool.ToolName);

        // Assert
        var tools = services.BuildServiceProvider().GetRequiredService<IOptions<AIToolDefinitionOptions>>().Value;

        Assert.True(tools.Tools[SafeTool.ToolName].AccessRule.IsAnonymousSafe);
        Assert.True(tools.Tools[OtherSafeTool.ToolName].AccessRule.IsAnonymousSafe);
        Assert.Null(tools.Tools[UnsafeTool.ToolName].AccessRule);
    }

    [Fact]
    public void AToolThatAsksForAnApproval_IsNotGivenToVisitors()
    {
        // Arrange
        var services = new ServiceCollection();

        // Act
        services.AddCoreAITool<SafeTool>(SafeTool.ToolName).AnonymousSafe().Selectable();
        services.AddCoreAITool<OtherSafeTool>(OtherSafeTool.ToolName).AsExternal().AnonymousSafe().Selectable();

        // Assert
        var tools = services.BuildServiceProvider().GetRequiredService<IOptions<AIToolDefinitionOptions>>().Value;

        Assert.True(tools.IsSafeForVisitors(SafeTool.ToolName));
        Assert.False(tools.IsSafeForVisitors(OtherSafeTool.ToolName));
        Assert.False(tools.IsSafeForVisitors("unknown"));
        Assert.False(tools.IsSafeForVisitors(null));
    }

    [Fact]
    public void AToolNobodyCanSelect_IsNotGivenToVisitors()
    {
        // Arrange
        var services = new ServiceCollection();

        // Act
        services.AddCoreAITool<SafeTool>(SafeTool.ToolName).AnonymousSafe();
        services.AddCoreAITool<HiddenSafeTool>(HiddenSafeTool.ToolName).AnonymousSafe().Hidden();

        // Assert
        var tools = services.BuildServiceProvider().GetRequiredService<IOptions<AIToolDefinitionOptions>>().Value;

        Assert.False(tools.IsSafeForVisitors(SafeTool.ToolName));
        Assert.False(tools.IsSafeForVisitors(HiddenSafeTool.ToolName));
    }

    [Fact]
    public async Task GetTools_ListsOnlyTheSelectedSelectableToolsThatAreMarked()
    {
        // Arrange
        var service = CreateService(new WebMcpOptions
        {
            Tools = [SafeTool.ToolName, UnsafeTool.ToolName, HiddenSafeTool.ToolName],
        });

        // Act
        var tools = await service.GetToolsAsync(TestContext.Current.CancellationToken);

        // Assert
        var tool = Assert.Single(tools);

        Assert.Equal(SafeTool.ToolName, tool.Name);
        Assert.Equal("Safe tool", tool.Title);
    }

    [Fact]
    public async Task GetTools_ListsEveryMarkedToolWhenAllToolsAreExposed()
    {
        // Arrange
        var service = CreateService(new WebMcpOptions { ExposeAllTools = true });

        // Act
        var names = (await service.GetToolsAsync(TestContext.Current.CancellationToken)).Select(tool => tool.Name).Order(StringComparer.Ordinal);

        // Assert
        Assert.Equal([OtherSafeTool.ToolName, SafeTool.ToolName], names);
    }

    /// <summary>
    /// Verifies that the storefront asks the access gate before it offers a tool, for a visitor: a marked, selected tool
    /// the gate refuses is neither listed nor called, so the gate stays the one place that decides.
    /// </summary>
    [Fact]
    public async Task AToolTheGateRefusesAVisitor_IsNeitherListedNorCalled()
    {
        // Arrange
        var gate = new Mock<IAIToolAccessGate>();
        gate
            .Setup(g => g.CanOfferAsync(It.IsAny<AIToolAccessSubject>(), It.IsAny<AIToolCaller>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((AIToolAccessSubject subject, AIToolCaller caller, CancellationToken _) => caller.IsVisitor && subject.Name != SafeTool.ToolName);

        var service = CreateService(new WebMcpOptions { ExposeAllTools = true }, gate.Object);

        // Act
        var names = (await service.GetToolsAsync(TestContext.Current.CancellationToken)).Select(tool => tool.Name);
        var call = await service.InvokeAsync(SafeTool.ToolName, new Dictionary<string, object> { ["text"] = "hi" }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal([OtherSafeTool.ToolName], names);
        Assert.Equal(WebMcpToolInvocationStatus.NotFound, call.Status);
        gate.Verify(g => g.CanOfferAsync(It.IsAny<AIToolAccessSubject>(), It.Is<AIToolCaller>(c => !c.IsVisitor), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// Verifies that the storefront asks the access gate about the call too, with its arguments: a tool the gate offers
    /// but whose call it refuses is not found, and it does not run.
    /// </summary>
    [Fact]
    public async Task ACallTheGateRefuses_IsNotFound_ThoughTheToolIsOffered()
    {
        // Arrange
        var gate = new Mock<IAIToolAccessGate>();
        gate
            .Setup(g => g.CanOfferAsync(It.IsAny<AIToolAccessSubject>(), It.IsAny<AIToolCaller>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        gate
            .Setup(g => g.CanCallAsync(It.IsAny<AIToolAccessSubject>(), It.IsAny<AIToolCaller>(), It.IsAny<AIFunctionArguments>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((AIToolAccessSubject _, AIToolCaller caller, AIFunctionArguments arguments, CancellationToken _) =>
                caller.IsVisitor && arguments.TryGetValue("text", out var text) && Equals(text, "allowed") ? AIToolAccessDecision.Allow() : AIToolAccessDecision.Refuse());

        var service = CreateService(new WebMcpOptions { ExposeAllTools = true }, gate.Object);
        EchoTool.LastCaller = null;

        // Act
        var refused = await service.InvokeAsync(SafeTool.ToolName, new Dictionary<string, object> { ["text"] = "refused" }, TestContext.Current.CancellationToken);
        var ranAfterRefusal = EchoTool.LastCaller is not null;
        var allowed = await service.InvokeAsync(SafeTool.ToolName, new Dictionary<string, object> { ["text"] = "allowed" }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(WebMcpToolInvocationStatus.NotFound, refused.Status);
        Assert.False(ranAfterRefusal);
        Assert.Equal(WebMcpToolInvocationStatus.Succeeded, allowed.Status);
    }

    /// <summary>
    /// Verifies that a storefront call the gate refuses is audited as denied, on the WebMCP path, with the names of the
    /// arguments it was sent. The gate's own reason, which can quote the arguments, is kept only where argument values are.
    /// </summary>
    [Theory]
    [InlineData(true, "call_access: limit reached")]
    [InlineData(false, "call_access")]
    public async Task ACallTheGateRefuses_IsAuditedOnTheWebMcpPath_WithTheGatesReason(bool logArgumentValues, string reason)
    {
        // Arrange
        var gate = new Mock<IAIToolAccessGate>();
        gate
            .Setup(g => g.CanOfferAsync(It.IsAny<AIToolAccessSubject>(), It.IsAny<AIToolCaller>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        gate
            .Setup(g => g.CanCallAsync(It.IsAny<AIToolAccessSubject>(), It.IsAny<AIToolCaller>(), It.IsAny<AIFunctionArguments>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(AIToolAccessDecision.Refuse("limit reached"));
        var audit = new CapturingAuditSink();
        var service = CreateService(new WebMcpOptions { ExposeAllTools = true }, gate.Object, audit: audit, logArgumentValues: logArgumentValues);

        // Act
        var result = await service.InvokeAsync(SafeTool.ToolName, new Dictionary<string, object> { ["text"] = "hi" }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(WebMcpToolInvocationStatus.NotFound, result.Status);
        var record = Assert.Single(audit.Records);
        Assert.Equal(AIToolAuditOutcome.Denied, record.Outcome);
        Assert.Equal(SafeTool.ToolName, record.ToolName);
        Assert.Equal(reason, record.Reason);
        Assert.Equal(AIToolCallPath.WebMcp, record.Path);
        Assert.Equal(AIToolCallerTrust.Visitor, record.CallerTrust);
        Assert.Contains("text", record.Arguments.Keys);
    }

    /// <summary>
    /// Verifies that a tool chosen for the storefront that visitors may not use is audited as not offered when the tools
    /// are listed, and its call as denied; a name nothing exposes, and the unsafe tools "expose all" never meant, are not.
    /// </summary>
    [Fact]
    public async Task AChosenToolVisitorsMayNotUse_IsAuditedAsNotOffered_AndItsCallAsDenied()
    {
        // Arrange
        var audit = new CapturingAuditSink();
        var chosen = CreateService(new WebMcpOptions { Tools = [SafeTool.ToolName, UnsafeTool.ToolName] }, audit: audit);
        var exposeAll = new CapturingAuditSink();
        var all = CreateService(new WebMcpOptions { ExposeAllTools = true }, audit: exposeAll);

        // Act
        var listed = (await chosen.GetToolsAsync(TestContext.Current.CancellationToken)).Select(tool => tool.Name).ToList();
        var call = await chosen.InvokeAsync(UnsafeTool.ToolName, new Dictionary<string, object> { ["text"] = "hi" }, TestContext.Current.CancellationToken);
        var unknown = await chosen.InvokeAsync("noSuchTool", null, TestContext.Current.CancellationToken);
        await all.GetToolsAsync(TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal([SafeTool.ToolName], listed);
        Assert.Equal(WebMcpToolInvocationStatus.NotFound, call.Status);
        Assert.Equal(WebMcpToolInvocationStatus.NotFound, unknown.Status);
        Assert.Equal(2, audit.Records.Count);

        var notOffered = audit.Records[0];
        Assert.Equal(AIToolAuditOutcome.NotOffered, notOffered.Outcome);
        Assert.Equal(AIToolCallPath.WebMcp, notOffered.Path);
        Assert.Equal("not_allowed", notOffered.DeniedToolReasons[UnsafeTool.ToolName]);

        var denied = audit.Records[1];
        Assert.Equal(AIToolAuditOutcome.Denied, denied.Outcome);
        Assert.Equal(UnsafeTool.ToolName, denied.ToolName);
        Assert.Equal("not_offered", denied.Reason);
        Assert.Equal(AIToolCallPath.WebMcp, denied.Path);
        Assert.Equal(0, UnsafeTool.Calls);

        Assert.Empty(exposeAll.Records);
    }

    /// <summary>
    /// Verifies that a storefront tool runs for a visitor, whoever is signed in where the page loads: a tool that reads
    /// the caller never acts as the person whose browser holds the page.
    /// </summary>
    [Fact]
    public async Task AStorefrontCall_RunsForAVisitor_ThoughAUserIsSignedIn()
    {
        // Arrange
        var signedIn = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "ana")], "test"));
        var service = CreateService(new WebMcpOptions { ExposeAllTools = true }, user: signedIn);
        EchoTool.LastCaller = null;

        // Act
        var result = await service.InvokeAsync(SafeTool.ToolName, new Dictionary<string, object> { ["text"] = "hi" }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(WebMcpToolInvocationStatus.Succeeded, result.Status);
        Assert.NotNull(EchoTool.LastCaller);
        Assert.True(AIToolCaller.FromPrincipal(EchoTool.LastCaller).IsVisitor);
    }

    [Fact]
    public async Task InvokeAsync_RefusesAToolThatIsNotMarkedEvenWhenItIsSelected()
    {
        // Arrange
        var service = CreateService(new WebMcpOptions { ExposeAllTools = true });

        // Act
        var result = await service.InvokeAsync(UnsafeTool.ToolName, new Dictionary<string, object>(), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(WebMcpToolInvocationStatus.NotFound, result.Status);
        Assert.Equal(0, UnsafeTool.Calls);
    }

    [Fact]
    public async Task InvokeAsync_RefusesAMarkedToolTheSettingsDoNotSelect()
    {
        // Arrange
        var service = CreateService(new WebMcpOptions { Tools = [SafeTool.ToolName] });

        // Act
        var result = await service.InvokeAsync(OtherSafeTool.ToolName, null, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(WebMcpToolInvocationStatus.NotFound, result.Status);
    }

    [Fact]
    public async Task InvokeAsync_CallsAMarkedSelectedTool()
    {
        // Arrange
        var service = CreateService(new WebMcpOptions { Tools = [SafeTool.ToolName] });

        // Act
        var result = await service.InvokeAsync(SafeTool.ToolName, new Dictionary<string, object> { ["text"] = "hello" }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(WebMcpToolInvocationStatus.Succeeded, result.Status);
        Assert.Equal("safe: hello", result.Text);
    }

    [Fact]
    public async Task GetToolsEndpoint_AnswersNotFoundWhileTheStorefrontToolsAreOff()
    {
        // Arrange
        var service = CreateService(new WebMcpOptions { ExposeAllTools = true });

        // Act
        var result = await StorefrontWebMcpEndpoints.GetToolsAsync(PageOptions(enabled: false), service, new DefaultHttpContext());

        // Assert
        Assert.IsType<NotFound>(result);
    }

    [Fact]
    public async Task GetToolsEndpoint_ListsTheStorefrontToolsToAnonymousVisitors()
    {
        // Arrange
        var service = CreateService(new WebMcpOptions { ExposeAllTools = true });

        // Act
        var result = await StorefrontWebMcpEndpoints.GetToolsAsync(PageOptions(enabled: true), service, new DefaultHttpContext());

        // Assert
        var ok = Assert.IsType<Ok<WebMcpToolListResponse>>(result);

        Assert.DoesNotContain(ok.Value.Tools, tool => tool.Name == UnsafeTool.ToolName);
        Assert.Contains(ok.Value.Tools, tool => tool.Name == SafeTool.ToolName);
    }

    [Fact]
    public async Task InvokeEndpoint_AnswersNotFoundWhileTheStorefrontToolsAreOff()
    {
        // Arrange
        var service = CreateService(new WebMcpOptions { ExposeAllTools = true });

        // Act
        var result = await StorefrontWebMcpEndpoints.InvokeAsync(SafeTool.ToolName, AnonymousRequest("{}"), PageOptions(enabled: false), Antiforgery(valid: true), service);

        // Assert
        Assert.IsType<NotFound>(result);
    }

    [Fact]
    public async Task InvokeEndpoint_RefusesAnAnonymousCallToAToolThatIsNotMarked()
    {
        // Arrange
        var service = CreateService(new WebMcpOptions { ExposeAllTools = true });

        // Act
        var result = await StorefrontWebMcpEndpoints.InvokeAsync(UnsafeTool.ToolName, AnonymousRequest("{}"), PageOptions(enabled: true), Antiforgery(valid: true), service);

        // Assert
        Assert.IsType<NotFound>(result);
        Assert.Equal(0, UnsafeTool.Calls);
    }

    [Fact]
    public async Task InvokeEndpoint_AnswersBadRequestWithoutAValidAntiforgeryToken()
    {
        // Arrange
        var service = CreateService(new WebMcpOptions { ExposeAllTools = true });

        // Act
        var result = await StorefrontWebMcpEndpoints.InvokeAsync(SafeTool.ToolName, AnonymousRequest("{}"), PageOptions(enabled: true), Antiforgery(valid: false), service);

        // Assert
        Assert.IsType<BadRequest<string>>(result);
    }

    [Fact]
    public async Task InvokeEndpoint_AnswersBadRequestWhenTheInputIsNotAJsonObject()
    {
        // Arrange
        var service = CreateService(new WebMcpOptions { ExposeAllTools = true });

        // Act
        var result = await StorefrontWebMcpEndpoints.InvokeAsync(SafeTool.ToolName, AnonymousRequest("[1]"), PageOptions(enabled: true), Antiforgery(valid: true), service);

        // Assert
        Assert.IsType<BadRequest<string>>(result);
    }

    [Fact]
    public async Task InvokeEndpoint_CallsAMarkedToolForAnAnonymousVisitor()
    {
        // Arrange
        var service = CreateService(new WebMcpOptions { ExposeAllTools = true });

        // Act
        var result = await StorefrontWebMcpEndpoints.InvokeAsync(SafeTool.ToolName, AnonymousRequest("""{ "text": "hi" }"""), PageOptions(enabled: true), Antiforgery(valid: true), service);

        // Assert
        var ok = Assert.IsType<Ok<WebMcpToolCallResponse>>(result);

        Assert.False(ok.Value.IsError);
        Assert.Equal("safe: hi", Assert.Single(ok.Value.Content).Text);
    }

    private static StorefrontWebMcpToolService CreateService(WebMcpOptions options, IAIToolAccessGate gate = null, ClaimsPrincipal user = null, IAIToolAuditSink audit = null, bool logArgumentValues = false)
    {
        var services = new ServiceCollection();
        services.Configure<AIToolAuditOptions>(auditOptions => auditOptions.LogArgumentValues = logArgumentValues);

        // The user of the request, read by the tools through the user accessor.
        var httpContextAccessor = new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = user ?? new ClaimsPrincipal(new ClaimsIdentity()) } };
        services.AddSingleton<IUserAccessor>(new UserAccessor(httpContextAccessor));

        // The real access gate decides unless a test replaces it.
        services.AddLogging();
        services.AddAuthorizationCore();

        services.AddCoreAITool<SafeTool>(SafeTool.ToolName).WithTitle("Safe tool").AnonymousSafe().Selectable();
        services.AddCoreAITool<OtherSafeTool>(OtherSafeTool.ToolName).AnonymousSafe().Selectable();
        services.AddCoreAITool<UnsafeTool>(UnsafeTool.ToolName).Selectable();

        // Safe for anyone, but a system tool, which is never offered outside the server.
        services.AddCoreAITool<HiddenSafeTool>(HiddenSafeTool.ToolName).AnonymousSafe();

        if (gate is not null)
        {
            services.AddSingleton(gate);
        }

        if (audit is not null)
        {
            services.AddSingleton(audit);
        }

        var provider = services.BuildServiceProvider();
        var monitor = new Mock<IOptionsMonitor<WebMcpOptions>>();

        monitor
            .Setup(m => m.CurrentValue)
            .Returns(options);

        return new StorefrontWebMcpToolService(
            provider,
            provider.GetRequiredService<IOptions<AIToolDefinitionOptions>>(),
            monitor.Object,
            NullLogger<StorefrontWebMcpToolService>.Instance);
    }

    private static IOptionsSnapshot<WebMcpPageOptions> PageOptions(bool enabled)
    {
        var snapshot = new Mock<IOptionsSnapshot<WebMcpPageOptions>>();

        snapshot
            .Setup(s => s.Value)
            .Returns(new WebMcpPageOptions { EnableStorefrontTools = enabled });

        return snapshot.Object;
    }

    private static IAntiforgery Antiforgery(bool valid)
    {
        var antiforgery = new Mock<IAntiforgery>();

        antiforgery
            .Setup(service => service.IsRequestValidAsync(It.IsAny<HttpContext>()))
            .ReturnsAsync(valid);

        return antiforgery.Object;
    }

    private static DefaultHttpContext AnonymousRequest(string body)
    {
        var bytes = Encoding.UTF8.GetBytes(body);
        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity()),
        };

        httpContext.Request.Body = new MemoryStream(bytes);
        httpContext.Request.ContentLength = bytes.Length;
        httpContext.Request.ContentType = "application/json";

        return httpContext;
    }

    private sealed class CapturingAuditSink : IAIToolAuditSink
    {
        public List<AIToolAuditRecord> Records { get; } = [];

        public Task RecordAsync(AIToolAuditRecord record, CancellationToken cancellationToken = default)
        {
            Records.Add(record);

            return Task.CompletedTask;
        }
    }

    private abstract class EchoTool : AIFunction
    {
        public override JsonElement JsonSchema { get; } = JsonElement.Parse("""{ "type": "object" }""");

        // The principal the last call ran for, as a tool reads it.
        public static ClaimsPrincipal LastCaller { get; set; }

        protected override ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
        {
            LastCaller = arguments.Services?.GetService<IUserAccessor>()?.User;
            OnCalled();

            arguments.TryGetValue("text", out var value);

            var text = value is JsonElement element ? element.GetString() : value as string;

            return ValueTask.FromResult<object>($"{Prefix}: {text}");
        }

        protected abstract string Prefix { get; }

        protected virtual void OnCalled()
        {
        }
    }

    private sealed class SafeTool : EchoTool
    {
        public const string ToolName = "safeTool";

        public override string Name => ToolName;

        protected override string Prefix => "safe";
    }

    private sealed class OtherSafeTool : EchoTool
    {
        public const string ToolName = "otherSafeTool";

        public override string Name => ToolName;

        protected override string Prefix => "other";
    }

    private sealed class HiddenSafeTool : EchoTool
    {
        public const string ToolName = "hiddenSafeTool";

        public override string Name => ToolName;

        protected override string Prefix => "hidden";
    }

    private sealed class UnsafeTool : EchoTool
    {
        public const string ToolName = "unsafeTool";

        private static int _calls;

        public static int Calls => _calls;

        public override string Name => ToolName;

        protected override string Prefix => "unsafe";

        protected override void OnCalled()
            => Interlocked.Increment(ref _calls);
    }
}
