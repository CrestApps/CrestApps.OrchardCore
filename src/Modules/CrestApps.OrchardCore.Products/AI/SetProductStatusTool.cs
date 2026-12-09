using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Products.Core.Services;
using Microsoft.Extensions.AI;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Products.AI;

/// <summary>
/// Publishes a product, takes it off sale by unpublishing it, or deletes it, as the content list's actions do
/// (<see cref="ProductChangeService.PublishAsync"/>, <see cref="ProductChangeService.UnpublishAsync"/> and
/// <see cref="ProductChangeService.DeleteAsync"/>): publishing and unpublishing need <c>PublishContent</c> on the product,
/// deleting needs <c>DeleteContent</c>. Deleting removes every version; orders keep what they recorded of the product. It
/// asks for approval.
/// </summary>
internal sealed class SetProductStatusTool : ProductsAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "setProductStatus";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "contentItemId": {
          "type": "string",
          "description": "The product's content item id, from listProducts."
        },
        "status": {
          "type": "string",
          "enum": ["publish", "unpublish", "delete"],
          "description": "publish puts the product's latest version on sale, its unpublished changes included; unpublish takes it off sale and keeps it as a draft; delete removes the product with all its versions, which can't be undone."
        }
      },
      "required": ["contentItemId", "status"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Publishes a product (its latest version, unpublished changes included), takes it off sale by unpublishing it, or deletes it with all its versions. Publishing and unpublishing need the permission to publish the product, deleting the permission to delete it.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => null;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var status = ReadString(arguments, "status");

        if (status is not ("publish" or "unpublish" or "delete"))
        {
            return "Nothing was changed: status must be publish, unpublish or delete.";
        }

        var (latest, _, error) = await LoadProductAsync(services, ReadString(arguments, "contentItemId"));

        if (latest is null)
        {
            return error;
        }

        var changes = ProductChangeService.From(services);
        var refusal = status switch
        {
            "publish" => await changes.PublishAsync(caller, latest),
            "unpublish" => await changes.UnpublishAsync(caller, latest),
            _ => await changes.DeleteAsync(caller, latest),
        };

        if (refusal is not null)
        {
            return refusal;
        }

        return Json(new
        {
            contentItemId = latest.ContentItemId,
            title = latest.DisplayText,
            status = status switch
            {
                "publish" => "published",
                "unpublish" => "unpublished",
                _ => "deleted",
            },
            message = status switch
            {
                "publish" => "The product is published and on sale.",
                "unpublish" => "The product is unpublished: the shop no longer shows or sells it. It is kept as a draft.",
                _ => "The product was deleted.",
            },
        });
    }
}
