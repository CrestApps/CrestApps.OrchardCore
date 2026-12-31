using CrestApps.Core.AI.Mcp.Services;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using YesSql;

namespace CrestApps.OrchardCore.Commerce.IntegrationTests.Mcp;

/// <summary>
/// Resources whose lists and contents are noted in the tenant's database, as a provider that counts its uses would.
/// </summary>
internal sealed class NotingResourceService : IMcpServerResourceService
{
    private readonly ISession _session;

    public NotingResourceService(ISession session)
    {
        _session = session;
    }

    /// <inheritdoc/>
    public async Task<IList<Resource>> ListAsync()
    {
        await _session.SaveAsync(new McpNote { Text = "resources/list" });

        return [];
    }

    /// <inheritdoc/>
    public async Task<IList<ResourceTemplate>> ListTemplatesAsync()
    {
        await _session.SaveAsync(new McpNote { Text = "resources/templates/list" });

        return [];
    }

    /// <inheritdoc/>
    public async Task<ReadResourceResult> ReadAsync(RequestContext<ReadResourceRequestParams> request, CancellationToken cancellationToken = default)
    {
        await _session.SaveAsync(new McpNote { Text = $"resources/read {request.Params.Uri}" }, cancellationToken: cancellationToken);

        return request.Params.Uri == "test://missing"
            ? throw new InvalidOperationException("The resource is missing.")
            : new ReadResourceResult { Contents = [] };
    }
}
