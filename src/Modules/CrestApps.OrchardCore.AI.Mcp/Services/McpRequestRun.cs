using CrestApps.Core.Support;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Builders;
using OrchardCore.Environment.Shell.Scope;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.AI.Mcp.Services;

/// <summary>
/// One request of an MCP client, run in a shell scope of its own. The client gets the answer once the work is stored, or
/// undone when the request failed. What the work left for after its scope, such as sending a webhook, runs after the answer.
/// </summary>
/// <remarks>
/// A failed request that stored nothing leaves nothing behind: what it left for later doesn't run either. When a tool had
/// committed a part of its work, only what came after its last commit is undone, and the scope ends as that of a request that
/// went well, so the cached copies, routes and webhooks of the stored part follow it. A failure after that, also one of the
/// commit or of what the commit sets off, such as a document that is kept in a file, is an error, as in every other Orchard
/// Core request.
/// </remarks>
/// <typeparam name="TParams">The parameters of the request.</typeparam>
/// <typeparam name="TResult">The answer to it.</typeparam>
internal sealed class McpRequestRun<TParams, TResult>
{
    private readonly McpRequestHandler<TParams, TResult> _next;
    private readonly RequestContext<TParams> _request;
    private readonly Func<TResult, bool> _isFailure;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IShellHost _shellHost;
    private readonly ShellSettings _shellSettings;
    private readonly ILogger _logger;
    private readonly McpHeldAuditRecords _auditRecords = new();
    private readonly TaskCompletionSource<TResult> _answer = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private ShellContext _shellContext;
    private McpRequestChanges _changes;
    private TResult _result;
    private Exception _failure;

    /// <summary>
    /// Initializes a new instance of the <see cref="McpRequestRun{TParams, TResult}"/> class.
    /// </summary>
    /// <param name="next">What handles the request.</param>
    /// <param name="request">The request.</param>
    /// <param name="isFailure">Whether an answer says that the request failed, or <see langword="null"/> when none does.</param>
    public McpRequestRun(
        McpRequestHandler<TParams, TResult> next,
        RequestContext<TParams> request,
        Func<TResult, bool> isFailure)
    {
        _next = next;
        _request = request;
        _isFailure = isFailure;
        _httpContextAccessor = request.Services.GetRequiredService<IHttpContextAccessor>();
        _shellHost = request.Services.GetRequiredService<IShellHost>();
        _shellSettings = request.Services.GetRequiredService<ShellSettings>();
        _logger = request.Services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(McpRequestScopes));
    }

    /// <summary>
    /// Runs the request.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token of the request.</param>
    /// <returns>The answer, as soon as the work is stored or undone.</returns>
    /// <exception cref="InvalidOperationException">The HTTP request that brought it is over.</exception>
    public Task<TResult> RunAsync(CancellationToken cancellationToken)
    {
        var ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        // A request that is over has no caller to run for.
        if (_httpContextAccessor.HttpContext?.Features.Get<McpHttpRequest>()?.TryKeepOpen(ended.Task) != true)
        {
            throw new InvalidOperationException("An MCP request can't run after the HTTP request that brought it.");
        }

        _ = RunToTheEndAsync(ended, cancellationToken);

        return _answer.Task;
    }

    private async Task RunToTheEndAsync(TaskCompletionSource ended, CancellationToken cancellationToken)
    {
        var isCutShort = false;

        try
        {
            var requestScope = await _shellHost.GetScopeAsync(_shellSettings);
            _shellContext = requestScope.ShellContext;

            await requestScope.UsingAsync(scope => HandleAsync(scope, cancellationToken));
        }
        catch (Exception exception)
        {
            if (!_answer.Task.IsCompleted)
            {
                // Without a failure of the request itself its work could not be stored.
                _failure ??= exception;
                isCutShort = true;
            }

            if (!ReferenceEquals(exception, _failure))
            {
                _logger.LogError(exception, "Something that runs after the work of an MCP request failed. It does not change the answer to the request.");
            }
        }

        try
        {
            // The scope has answered, unless something before that failed.
            await AnswerAsync();

            if (isCutShort && _changes is not null)
            {
                await RunSkippedWorkAsync(_changes.DropWorkOfUndoneChanges());
            }
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "The end of an MCP request failed.");
            _answer.TrySetException(exception);
        }
        finally
        {
            ended.SetResult();
        }
    }

    private async Task HandleAsync(ShellScope scope, CancellationToken cancellationToken)
    {
        _changes = new McpRequestChanges(scope);
        ShellScope.SetFeature(_changes);
        ShellScope.SetFeature(_auditRecords);

        // Whatever makes the scope undo its work fails the request: the handler, and an event of a tenant that shuts down.
        scope.AddExceptionHandler((_, exception) =>
        {
            _failure = exception;

            return Task.CompletedTask;
        });

        _request.Services = scope.ServiceProvider;

        try
        {
            _result = await _next(_request, cancellationToken);

            if (_isFailure?.Invoke(_result) == true)
            {
                // Only an exception makes the scope undo its work.
                throw new McpToolFailedException();
            }
        }
        catch (Exception exception) when (_changes.AreCommitted)
        {
            _failure = exception;

            // Drops what is not committed. A canceled session would keep the scope from finishing the part that is.
            await scope.ServiceProvider.GetRequiredService<ISession>().ResetAsync();
            _changes.DropWorkOfUndoneChanges();
        }
        finally
        {
            // The last thing the scope does before its signals and deferred tasks. Its session is committed or canceled by then.
            scope.RegisterBeforeDispose(_ => EndAsync(), last: true);
        }
    }

    private async Task EndAsync()
    {
        // A tool that cancels its session and answers in words has not failed, and what it deferred runs, as on every other
        // request: a refund tool does so when the provider may have given money back.
        if (_failure is not null)
        {
            _changes.DropWorkOfUndoneChanges();
        }

        await AnswerAsync();
    }

    // A scope that can't store its work skips what was deferred, also what has to run. Another scope, with nothing else to do,
    // takes that over and runs it in the same way.
    private async Task RunSkippedWorkAsync(IReadOnlyList<Func<ShellScope, Task>> work)
    {
        if (work.Count == 0)
        {
            return;
        }

        var scope = await _shellHost.GetScopeAsync(_shellSettings);

        await scope.UsingAsync(_ =>
        {
            foreach (var task in work)
            {
                ShellScope.AddDeferredTask(task);
            }

            return Task.CompletedTask;
        });
    }

    private async Task AnswerAsync()
    {
        if (_failure is not null)
        {
            _auditRecords.MarkRequestAsFailed();
        }

        await _auditRecords.WriteAsync(async write =>
        {
            var auditScope = await CreateAuditScopeAsync();

            await auditScope.UsingAsync(scope => write(scope.ServiceProvider));
        }, _logger);

        if (_failure is not null && _changes?.AreCommitted == true && !_answer.Task.IsCompleted)
        {
            // Tells why a webhook of a stored change is missing. The error is left out: it can hold what the tool was given.
            _logger.LogWarning("The MCP request for '{Name}' failed after it had stored changes. What it stored stays. Anything it changed after its last commit was undone, and the work it had queued for that was dropped.", GetName().SanitizeLogValue());
        }

        // A tool that answered with an error has said what went wrong.
        if (_failure is null or McpToolFailedException)
        {
            _answer.TrySetResult(_result);
        }
        else
        {
            _answer.TrySetException(_failure);
        }
    }

    private string GetName()
        => _request.Params switch
        {
            CallToolRequestParams tool => tool.Name,
            GetPromptRequestParams prompt => prompt.Name,
            _ => _request.JsonRpcRequest.Method,
        };

    // The tenant the request ran in writes the audit records: a tool that turned the Audit Trail off is still recorded there,
    // and the tenant that takes over would only log it. When the request was the last one there, that tenant is gone.
    private async Task<ShellScope> CreateAuditScopeAsync()
    {
        try
        {
            return new ShellScope(_shellContext);
        }
        catch (InvalidOperationException)
        {
            return await _shellHost.GetScopeAsync(_shellSettings);
        }
    }
}
