using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Security;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Mcp.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using OrchardCore.Environment.Shell.Builders;
using OrchardCore.Environment.Shell.Scope;

namespace CrestApps.OrchardCore.Tests.Mcp;

/// <summary>
/// The audit records of an MCP request are held while its work can still be undone, and written after it, each once and for
/// the caller it was recorded for.
/// </summary>
public sealed class McpRequestAuditSinkTests
{
    [Fact]
    public async Task RecordAsync_OutsideAnMcpRequest_WritesTheRecordAtOnce()
    {
        // Arrange
        var inner = new RecordingSink();
        var sink = new McpRequestAuditSink(inner, inner.UserAccessor, NullLogger<McpRequestAuditSink>.Instance);
        var record = new AIToolAuditRecord { ToolName = "saveCustomer" };

        // Act
        await sink.RecordAsync(record, TestContext.Current.CancellationToken);

        // Assert
        Assert.Same(record, Assert.Single(inner.Records).Record);
    }

    [Fact]
    public async Task RecordAsync_DuringAnMcpRequest_HoldsTheRecordUntilItIsWrittenForItsCaller()
    {
        // Arrange
        var inner = new RecordingSink();
        var sink = new McpRequestAuditSink(inner, inner.UserAccessor, NullLogger<McpRequestAuditSink>.Instance);
        var held = new McpHeldAuditRecords();
        var agent = CreateUser("agent");

        // Act
        await InShellScopeAsync(async () =>
        {
            ShellScope.SetFeature(held);

            // A tool that is an agent calls tools of its own under another identity.
            using (inner.UserAccessor.BeginScope(agent))
            {
                await sink.RecordAsync(new AIToolAuditRecord { ToolName = "inner" }, TestContext.Current.CancellationToken);
            }

            await sink.RecordAsync(new AIToolAuditRecord { ToolName = "outer" }, TestContext.Current.CancellationToken);
        });

        var writtenDuringTheRequest = inner.Records.Count;

        await WriteAsync(held, inner, sink);

        // Assert
        Assert.Equal(0, writtenDuringTheRequest);
        Assert.Equal(["inner", "outer"], inner.Records.Select(entry => entry.Record.ToolName));
        Assert.Same(agent, inner.Records[0].Caller);
        Assert.False(inner.Records[1].Caller.Identity.IsAuthenticated);
    }

    [Fact]
    public async Task RecordAsync_DuringAnMcpRequest_LogsWhoCalledWhatAtOnce()
    {
        // Arrange
        var inner = new RecordingSink();
        var log = new RecordingLogger();
        var sink = new McpRequestAuditSink(inner, inner.UserAccessor, log);

        // Act
        await InShellScopeAsync(async () =>
        {
            ShellScope.SetFeature(new McpHeldAuditRecords());

            await sink.RecordAsync(new AIToolAuditRecord { ToolName = "save\nCustomer", CallId = "call-1", CallerName = "nora", CallerId = "42" }, TestContext.Current.CancellationToken);
            await sink.RecordAsync(new AIToolAuditRecord { ToolName = "3 tool(s)", Outcome = AIToolAuditOutcome.NotOffered }, TestContext.Current.CancellationToken);
        });

        // Assert
        Assert.Equal("The call call-1 of the AI tool 'save Customer' by 'nora' (42) in an MCP request ended as Succeeded. It is recorded when the request ends.", Assert.Single(log.Messages));
        Assert.Empty(inner.Records);
    }

    [Fact]
    public async Task MarkRequestAsFailed_AddsTheReasonToTheCallsThatWereDone_AndKeepsEveryOutcome()
    {
        // Arrange
        var inner = new RecordingSink();
        var held = new McpHeldAuditRecords();
        held.Add(new AIToolAuditRecord { ToolName = "done", Outcome = AIToolAuditOutcome.Succeeded }, caller: null);
        held.Add(new AIToolAuditRecord { ToolName = "refused", Outcome = AIToolAuditOutcome.Denied, Reason = "call_access" }, caller: null);

        // Act
        held.MarkRequestAsFailed();
        await WriteAsync(held, inner, inner);

        // Assert
        Assert.Equal((AIToolAuditOutcome.Succeeded, McpHeldAuditRecords.RequestFailedReason), (inner.Records[0].Record.Outcome, inner.Records[0].Record.Reason));
        Assert.Equal((AIToolAuditOutcome.Denied, "call_access"), (inner.Records[1].Record.Outcome, inner.Records[1].Record.Reason));
    }

    [Fact]
    public async Task WriteAsync_ARecordThatCannotBeWritten_DoesNotKeepTheOthersFromBeingWritten()
    {
        // Arrange
        var inner = new RecordingSink { RefusedToolName = "second" };
        var held = new McpHeldAuditRecords();

        foreach (var name in new[] { "first", "second", "third" })
        {
            held.Add(new AIToolAuditRecord { ToolName = name }, caller: null);
        }

        // Act
        await WriteAsync(held, inner, inner);

        // Assert
        Assert.Equal(["first", "third"], inner.Records.Select(entry => entry.Record.ToolName));
    }

    private static Task WriteAsync(McpHeldAuditRecords held, RecordingSink inner, IAIToolAuditSink sink)
        => held.WriteAsync(write => write(inner.CreateServices(sink)), NullLogger.Instance);

    private static ClaimsPrincipal CreateUser(string name)
        => new(new ClaimsIdentity([new Claim(ClaimTypes.Name, name)], "test"));

    private static Task InShellScopeAsync(Func<Task> operation)
        => new ShellScope(new ShellContext
        {
            ServiceProvider = new ServiceCollection().BuildServiceProvider(),
        }).UsingServiceScopeAsync(_ => operation());

    private sealed class RecordingLogger : ILogger<McpRequestAuditSink>
    {
        public List<string> Messages { get; } = [];

        public IDisposable BeginScope<TState>(TState state)
            where TState : notnull
            => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception exception, Func<TState, Exception, string> formatter)
            => Messages.Add(formatter(state, exception));
    }

    private sealed class RecordingSink : IAIToolAuditSink
    {
        public IUserAccessor UserAccessor { get; } = new UserAccessor(new HttpContextAccessor());

        public string RefusedToolName { get; init; }

        public List<(AIToolAuditRecord Record, ClaimsPrincipal Caller)> Records { get; } = [];

        public Task RecordAsync(AIToolAuditRecord record, CancellationToken cancellationToken = default)
        {
            if (record.ToolName == RefusedToolName)
            {
                throw new InvalidOperationException("The record could not be written.");
            }

            Records.Add((record, UserAccessor.User));

            return Task.CompletedTask;
        }

        public ServiceProvider CreateServices(IAIToolAuditSink sink)
            => new ServiceCollection()
                .AddSingleton(sink)
                .AddSingleton(UserAccessor)
                .BuildServiceProvider();
    }
}
