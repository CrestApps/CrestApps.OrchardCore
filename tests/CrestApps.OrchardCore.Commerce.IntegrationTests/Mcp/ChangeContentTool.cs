using System.Text.Json;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Autoroute.Models;
using OrchardCore.ContentManagement;
using YesSql;

namespace CrestApps.OrchardCore.Commerce.IntegrationTests.Mcp;

/// <summary>
/// Deletes a content item or publishes a page, as the content tools do, with a commit of its own before or after the change,
/// and fails at the end when it is told to.
/// </summary>
internal sealed class ChangeContentTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "changeContent";

    /// <summary>
    /// The type of the pages.
    /// </summary>
    public const string PageType = "McpPage";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
        """
        {
          "type": "object",
          "properties": { "delete": { "type": "string" }, "publish": { "type": "string" }, "commit": { "type": "string" }, "fails": { "type": "boolean" } },
          "required": []
        }
        """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Deletes or publishes content.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        var session = arguments.Services.GetRequiredService<ISession>();
        var contentManager = arguments.Services.GetRequiredService<IContentManager>();
        var commit = Read("commit");

        // The content tools save what came before them first, usually nothing.
        await session.SaveChangesAsync(cancellationToken);

        if (commit == "before")
        {
            await session.SaveAsync(new McpNote { Text = $"committed before {Read("delete")}{Read("publish")}" }, cancellationToken: cancellationToken);
            await session.SaveChangesAsync(cancellationToken);
        }

        if (Read("delete") is { } id)
        {
            await contentManager.RemoveAsync(await contentManager.GetAsync(id, VersionOptions.Latest));
        }

        if (Read("publish") is { } path)
        {
            var page = await contentManager.NewAsync(PageType);
            page.DisplayText = path;
            page.Alter<AutoroutePart>(part => part.Path = path);

            await contentManager.CreateAsync(page, VersionOptions.Published);
        }

        if (commit == "after")
        {
            await session.SaveChangesAsync(cancellationToken);
        }

        return Read("fails") == "True"
            ? throw new InvalidOperationException("A later step failed.")
            : "Done.";

        string Read(string name)
            => arguments.TryGetValue(name, out var value) ? value?.ToString() : null;
    }
}
