using CrestApps.Core.AI.Tooling;
using CrestApps.Core.AI.WebMcp.Models;
using CrestApps.Core.AI.WebMcp.Services;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CrestApps.OrchardCore.AI.WebMcp.Services;

/// <summary>
/// Creates the WebMCP tool service of one content item: CrestApps.Core's <see cref="DefaultWebMcpToolService"/>,
/// limited to the tools the item's <see cref="Models.WebMcpPart"/> lists. It still checks that each tool is selectable,
/// and the access gate decides which of them the user may use.
/// </summary>
internal sealed class ContentItemWebMcpToolServiceFactory
{
    private readonly IServiceProvider _serviceProvider;
    private readonly IOptions<AIToolDefinitionOptions> _toolDefinitions;
    private readonly ILogger<DefaultWebMcpToolService> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="ContentItemWebMcpToolServiceFactory"/> class.
    /// </summary>
    /// <param name="serviceProvider">The request's service provider, which creates the tools.</param>
    /// <param name="toolDefinitions">The registered AI tool definitions.</param>
    /// <param name="logger">The logger.</param>
    public ContentItemWebMcpToolServiceFactory(
        IServiceProvider serviceProvider,
        IOptions<AIToolDefinitionOptions> toolDefinitions,
        ILogger<DefaultWebMcpToolService> logger)
    {
        _serviceProvider = serviceProvider;
        _toolDefinitions = toolDefinitions;
        _logger = logger;
    }

    /// <summary>
    /// Creates the tool service for the given tool names.
    /// </summary>
    /// <param name="tools">The tool and tool instance names the content item exposes.</param>
    /// <returns>The tool service.</returns>
    public IWebMcpToolService Create(IEnumerable<string> tools)
    {
        var options = new WebMcpOptions
        {
            ExposeAllTools = false,
            Tools = [.. (tools ?? []).Where(name => !string.IsNullOrWhiteSpace(name))],
        };

        return new DefaultWebMcpToolService(
            _serviceProvider,
            _toolDefinitions,
            new FixedOptionsMonitor<WebMcpOptions>(options),
            _logger);
    }
}
