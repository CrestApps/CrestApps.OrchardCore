using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Assets.Core.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;
using YesSql;

namespace CrestApps.OrchardCore.Assets.AI;

/// <summary>
/// Deletes an asset type no asset uses, as the Delete button of the Asset Types page does. It is an exception to "no
/// dedicated CRUD for setup records", with <c>saveAssetType</c>: the <c>assetType</c> record kind can't be written.
/// </summary>
internal sealed class DeleteAssetTypeTool : AssetToolBase
{
    public const string ToolName = "deleteAssetType";

    private static readonly JsonElement _schema = Schema("""
    {
      "type": "object",
      "properties": {
        "id": { "type": "string", "description": "The asset type's ID, from listRecords with the assetType kind." }
      },
      "required": ["id"],
      "additionalProperties": false
    }
    """);

    public override string Name => ToolName;

    public override string Description => "Deletes an asset type that no asset uses. It can't be undone; a type in use is refused.";

    public override JsonElement JsonSchema => _schema;

    protected override Permission Permission => AssetsPermissions.ManageAssets;

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var id = AssetTools.Read(arguments, "id");
        var manager = services.GetRequiredService<AssetTypeManager>();
        var type = id is null ? null : await manager.FindByIdAsync(id, cancellationToken);

        if (type is null)
        {
            return $"Nothing was deleted: no asset type has the ID '{id}'. Use listRecords with the assetType kind to find it.";
        }

        if (await services.GetRequiredService<AssetStore>().IsTypeUsedAsync(type.ItemId, cancellationToken))
        {
            return $"Nothing was deleted: assets use the type {type.Name}. Change their type first with saveAsset.";
        }

        await manager.DeleteAsync(type, cancellationToken);
        await services.GetRequiredService<ISession>().SaveChangesAsync(cancellationToken);

        return AssetTools.Json(new { deleted = true, id = type.ItemId, name = type.Name });
    }
}
