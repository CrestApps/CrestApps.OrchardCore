using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Assets.Core.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;
using YesSql;

namespace CrestApps.OrchardCore.Assets.AI;

/// <summary>
/// Deletes an asset as the Delete button of its page does: refused while other assets are inside it or another module
/// still uses it (work orders, visits, stock...), with the advice to set it Retired instead.
/// </summary>
internal sealed class DeleteAssetTool : AssetToolBase
{
    public const string ToolName = "deleteAsset";

    private static readonly JsonElement _schema = Schema("""
    {
      "type": "object",
      "properties": {
        "asset": { "type": "string", "description": "The asset's ID or number (such as A-000123), from listAssets." }
      },
      "required": ["asset"],
      "additionalProperties": false
    }
    """);

    public override string Name => ToolName;

    public override string Description => "Deletes an asset with nothing inside it and nothing using it. It can't be undone. When something still uses the asset, set its status to Retired with saveAsset instead.";

    public override JsonElement JsonSchema => _schema;

    protected override Permission Permission => AssetsPermissions.ManageAssets;

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var key = AssetTools.Read(arguments, "asset");

        if (key is null)
        {
            return "Give the asset's ID or number, from listAssets.";
        }

        var asset = await AssetTools.FindAsync(services, key, cancellationToken);

        if (asset is null)
        {
            return $"Nothing was deleted: no asset has the ID or number '{key}'. Use listAssets to find it.";
        }

        if ((await services.GetRequiredService<AssetService>().ChildrenAsync(asset.ItemId, cancellationToken)).Count > 0)
        {
            return $"Nothing was deleted: other assets are inside {asset.Name}. Move or delete them first, or set its status to Retired with saveAsset.";
        }

        var reasons = await services.GetRequiredService<AssetStore>().GetUsageReasonsAsync(asset, cancellationToken);

        if (reasons.Count > 0)
        {
            return $"Nothing was deleted: {asset.Name} is still used. {string.Join(" ", reasons)} Set its status to Retired with saveAsset instead.";
        }

        await services.GetRequiredService<AssetManager>().DeleteAsync(asset, cancellationToken);
        await services.GetRequiredService<ISession>().SaveChangesAsync(cancellationToken);

        return AssetTools.Json(new
        {
            deleted = true,
            id = asset.ItemId,
            number = asset.Number,
            name = asset.Name,
        });
    }
}
