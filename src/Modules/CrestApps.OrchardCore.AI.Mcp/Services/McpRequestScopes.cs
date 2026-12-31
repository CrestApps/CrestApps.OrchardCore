using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Server;
using OrchardCore.Data.Documents;

namespace CrestApps.OrchardCore.AI.Mcp.Services;

/// <summary>
/// Runs each request of an MCP client in a shell scope of its own.
/// </summary>
/// <remarks>
/// For a client with a session the MCP SDK runs a request in a plain service scope of the tenant's container, and Orchard
/// Core commits a YesSql session only for the shell scope it belongs to, so what a tool wrote was dropped with that scope.
/// Without a session the SDK uses the services of the HTTP request, which are committed after the client got its answer and
/// also when the tool failed. In a scope of its own the work is stored before the client is told so, in every session mode,
/// and undone when the request fails (<see cref="McpRequestRun{TParams, TResult}"/>).
/// </remarks>
internal static class McpRequestScopes
{
    /// <summary>
    /// Runs each tool, prompt and resource request in a shell scope of its own.
    /// </summary>
    /// <param name="builder">The MCP server builder.</param>
    /// <returns>The builder.</returns>
    public static IMcpServerBuilder WithShellScopes(this IMcpServerBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        return builder.WithRequestFilters(filters => filters
            .AddListToolsFilter(next => (request, cancellationToken) => InvokeAsync(next, request, isFailure: null, cancellationToken))
            .AddCallToolFilter(next => (request, cancellationToken) => InvokeAsync(next, request, result => result.IsError == true, cancellationToken))
            .AddListPromptsFilter(next => (request, cancellationToken) => InvokeAsync(next, request, isFailure: null, cancellationToken))
            .AddGetPromptFilter(next => (request, cancellationToken) => InvokeAsync(next, request, isFailure: null, cancellationToken))
            .AddListResourcesFilter(next => (request, cancellationToken) => InvokeAsync(next, request, isFailure: null, cancellationToken))
            .AddListResourceTemplatesFilter(next => (request, cancellationToken) => InvokeAsync(next, request, isFailure: null, cancellationToken))
            .AddReadResourceFilter(next => (request, cancellationToken) => InvokeAsync(next, request, isFailure: null, cancellationToken)));
    }

    /// <summary>
    /// Keeps each HTTP request open until the work of the MCP request it brought is done, and first commits what the HTTP
    /// request wrote itself.
    /// </summary>
    /// <remarks>
    /// The endpoint itself waits, not a callback of the HTTP request's shell scope: that scope finds out whether it is the
    /// last one of a released tenant, and has to shut it down, before it runs its callbacks. The response stays open too, as
    /// in every other Orchard Core request: the client has its answer by then, and must not send the next request over a
    /// connection that is still busy.
    /// </remarks>
    /// <typeparam name="TBuilder">The type of the endpoint builder.</typeparam>
    /// <param name="builder">The builder of the MCP endpoints.</param>
    /// <returns>The builder.</returns>
    public static TBuilder WaitForMcpRequests<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Add(endpoint =>
        {
            var next = endpoint.RequestDelegate;

            endpoint.RequestDelegate = async httpContext =>
            {
                await CommitAsync(httpContext.RequestServices);

                var httpRequest = new McpHttpRequest();
                httpContext.Features.Set(httpRequest);

                try
                {
                    await next(httpContext);
                }
                finally
                {
                    await httpRequest.EndAsync();
                }
            };
        });

        return builder;
    }

    // The MCP request stores its work in a session of its own. When something before the endpoint has written, such as a
    // module that counts requests, that open transaction holds the database's only write lock on SQLite: the MCP request
    // would wait on the HTTP request that waits for it until the busy timeout ran out, and an open event stream would block
    // every write of the tenant. A read keeps a connection from the pool in the same way, until as many requests as it has
    // connections wait for a second one. So both end now, in the way the end of the request does, which still follows.
    private static Task CommitAsync(IServiceProvider services)
        => services.GetRequiredService<IDocumentStore>().CommitAsync();

    private static async ValueTask<TResult> InvokeAsync<TParams, TResult>(
        McpRequestHandler<TParams, TResult> next,
        RequestContext<TParams> request,
        Func<TResult, bool> isFailure,
        CancellationToken cancellationToken)
    {
        var services = request.Services;

        try
        {
            return await new McpRequestRun<TParams, TResult>(next, request, isFailure).RunAsync(cancellationToken);
        }
        finally
        {
            request.Services = services;
        }
    }
}
