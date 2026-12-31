using CrestApps.Core.AI.Mcp.Services;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using YesSql;

namespace CrestApps.OrchardCore.Commerce.IntegrationTests.Mcp;

/// <summary>
/// Prompts whose list and text are noted in the tenant's database, as a provider that counts its uses would.
/// </summary>
internal sealed class NotingPromptService : IMcpServerPromptService
{
    private readonly ISession _session;

    public NotingPromptService(ISession session)
    {
        _session = session;
    }

    /// <inheritdoc/>
    public async Task<IList<Prompt>> ListAsync()
    {
        await _session.SaveAsync(new McpNote { Text = "prompts/list" });

        return [];
    }

    /// <inheritdoc/>
    public async Task<GetPromptResult> GetAsync(RequestContext<GetPromptRequestParams> request, CancellationToken cancellationToken = default)
    {
        await _session.SaveAsync(new McpNote { Text = "prompts/get" }, cancellationToken: cancellationToken);

        return new GetPromptResult { Messages = [] };
    }
}
