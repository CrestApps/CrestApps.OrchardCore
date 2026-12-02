using CrestApps.OrchardCore.AI.Agents;
using CrestApps.OrchardCore.AI.FileSources.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.FileSources;

/// <summary>
/// Adds the AI Knowledge Agent while the AI File Sources and AI features are on. It carries the file source tools; the
/// tools for AI data sources, web crawlers and profile documents join when their features are on.
/// </summary>
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "ai-knowledge-agent";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIAgentStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIAgentStartup(IStringLocalizer<AIAgentStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIAgent(AgentName, agent =>
        {
            agent.DisplayText = S["AI Knowledge Agent"];
            agent.Description = S["Works with the knowledge the AI answers from: lists, creates, edits, deletes, synchronizes and test-searches AI data sources (knowledge bases), lists, creates, edits, runs and deletes the file sources and web crawlers that fill them from folders, FTP servers and websites, and lists the documents an AI profile answers from. Hand it any job about AI knowledge bases, data sources, file sources, web crawlers or a profile's documents. Pass the data source, file source, crawler or profile names or ids, and the folders, websites and schedules the user gave."];
            agent.Instructions = """
                You work with the site's AI data sources and what fills them.
                - Start with listAIDataSources: it shows the data sources and the source types that can be created, before you save one with saveAIDataSource.
                - A file source needs an existing File data source and a web crawler an existing Web data source, so find or create the data source first, then use saveAIFileSource or saveAIWebCrawler. A file system path must be inside the tenant's own file-sources folder.
                - syncAIDataSource, runAIFileSource, runAIWebCrawler and saving a web crawler work in the background and spend embedding tokens. Run them only when the job asks, and say that the results take a while.
                - Before you delete a data source, check listAIFileSources and listAIWebCrawlers for what feeds it; the profiles, file sources and web crawlers that point at it are left with nothing to search.
                - Check what a knowledge base returns with searchAIDataSource, before and after a change.
                - Passwords, keys and connection strings are never taken; say that a person enters them on the admin page. listAIProfileDocuments only lists a profile's documents and cannot add or remove one.
                """;

            agent.AddTools(
                "listAIDataSources",
                "saveAIDataSource",
                "deleteAIDataSource",
                "syncAIDataSource",
                "searchAIDataSource",
                ListAIFileSourcesTool.TheName,
                SaveAIFileSourceTool.TheName,
                RunAIFileSourceTool.TheName,
                DeleteAIFileSourceTool.TheName,
                "listAIWebCrawlers",
                "saveAIWebCrawler",
                "runAIWebCrawler",
                "deleteAIWebCrawler",
                "listAIProfileDocuments");
        });
    }
}
