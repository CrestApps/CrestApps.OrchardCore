using System.Text.Json;
using CrestApps.Core.AI.Extensions;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Agent.Contents.Access;
using CrestApps.OrchardCore.AI.Agent.Flows;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;

namespace CrestApps.OrchardCore.AI.Agent.Menus;

/// <summary>
/// Returns the items of a menu as a flat, ordered tree, or lists the menus of the site.
/// </summary>
public sealed class GetMenuTreeTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "getMenuTree";

    internal const string MenuContentType = "Menu";

    private const int MaxItems = 200;

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "menu": {
          "type": "string",
          "description": "The menu: its content item ID, its alias (for example main-menu) or its title. Leave it out to list the menus of the site."
        }
      },
      "required": [],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Returns a menu's items as a flat, ordered tree: item ID, type, title, URL or linked content item, parent ID, depth and required permissions. The menu is given by content item ID, alias or title; without one it lists the site's menus. For a user who may edit the menu it reads the latest version, which is a draft when the menu has unpublished changes; for anyone else the published one. The version field says which.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object>()
    {
        ["Strict"] = false,
    };

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var services = arguments.Services;

        // The policy of the tool picked the version of each menu that the caller may see.
        var viewable = arguments.GetAuthorizedRecord<ViewableContentItems>();

        if (viewable is null)
        {
            return "Nothing was read: the user may see no menu.";
        }

        if (!arguments.TryGetFirstString("menu", out _))
        {
            return ListMenus(services, viewable.Items);
        }

        var menu = viewable.Items[0];
        var definition = await services.GetRequiredService<IContentDefinitionManager>().GetTypeDefinitionAsync(menu.ContentType);

        if (!MenuContent.IsMenu(definition))
        {
            return $"Content item '{menu.ContentItemId}' is a '{menu.ContentType}', not a menu. Call this tool without a menu to list the menus.";
        }

        var root = NestedContentItemTree.ToJson(services, menu);
        var entries = ContentItemListTree.Menu.GetEntries(root);

        return AgentToolResults.Json(new
        {
            menuContentItemId = menu.ContentItemId,
            displayText = menu.DisplayText,
            alias = MenuContent.GetAlias(root),
            version = menu.Published
                ? "published"
                : "draft",
            published = menu.Published,
            note = menu.Published
                ? null
                : "This is a draft of the menu. The site shows the published version until the menu is published.",
            items = entries.Take(MaxItems).Select(MenuContent.Describe),
            total = entries.Count,
            truncated = entries.Count > MaxItems
                ? true
                : (bool?)null,
        });
    }

    private static string ListMenus(IServiceProvider services, IReadOnlyList<ContentItem> contentItems)
    {
        var menus = new List<object>();

        foreach (var menu in contentItems)
        {
            menus.Add(new
            {
                menuContentItemId = menu.ContentItemId,
                displayText = menu.DisplayText,
                alias = MenuContent.GetAlias(NestedContentItemTree.ToJson(services, menu)),
                version = menu.Published
                    ? "published"
                    : "draft",
                published = menu.Published,
            });
        }

        return AgentToolResults.Json(new
        {
            menus,
            total = menus.Count,
        });
    }
}
