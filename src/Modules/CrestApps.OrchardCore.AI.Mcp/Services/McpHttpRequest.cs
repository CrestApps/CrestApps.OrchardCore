namespace CrestApps.OrchardCore.AI.Mcp.Services;

/// <summary>
/// The HTTP request that brought an MCP request. It stays open until the work of the MCP request is done, also when the
/// client closed the connection, because the caller, their permissions and the background jobs of the work are read from it.
/// </summary>
internal sealed class McpHttpRequest
{
    private readonly Lock _lock = new();
    private readonly List<Task> _work = [];
    private bool _isEnding;

    /// <summary>
    /// Keeps the request open until some work is done.
    /// </summary>
    /// <param name="work">The work.</param>
    /// <returns><see langword="false"/> when the request is ending already, so the work must not start.</returns>
    public bool TryKeepOpen(Task work)
    {
        lock (_lock)
        {
            if (_isEnding)
            {
                return false;
            }

            _work.Add(work);

            return true;
        }
    }

    /// <summary>
    /// Ends the request once the work it is kept open for is done.
    /// </summary>
    /// <returns>A task.</returns>
    public Task EndAsync()
    {
        lock (_lock)
        {
            _isEnding = true;

            return Task.WhenAll(_work);
        }
    }
}
