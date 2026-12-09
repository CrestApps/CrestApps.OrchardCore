using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Marketplace.Models;
using CrestApps.OrchardCore.Marketplace.Services;
using CrestApps.OrchardCore.Products.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Marketplace.AI;

/// <summary>
/// Sets the vendor a product is sold for, or takes the product back to the store, as the product's Vendor card does: the
/// vendor must exist, and the product's type must have the Vendor part. Sales of the product then earn the vendor its
/// share after the store's commission. It needs <c>ManageMarketplace</c> and <c>EditContent</c> on the product, and saves
/// a draft unless asked to publish (<see cref="ProductChangeService"/>).
/// </summary>
internal sealed class SetProductVendorTool : MarketplaceAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "setProductVendor";

    private static readonly JsonElement _jsonSchema = Schema($$"""
        {
          "type": "object",
          "properties": {
            "contentItemId": { "type": "string", "description": "The product's content item id, from listProducts." },
            "vendorId": { "type": ["string", "null"], "description": "The vendor's id, from listRecords with the kind vendor; null or empty to sell the product as the store's own." },
            "publish": { "type": "boolean", "description": "{{ProductChangeService.PublishDescription}}" }
          },
          "required": ["contentItemId"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Sets the marketplace vendor a product is sold for, or makes it the store's own again.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => MarketplacePermissions.ManageMarketplace;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var products = ProductChangeService.From(services);
        var (latest, type, error) = await products.LoadAsync(ReadString(arguments, "contentItemId"));

        if (latest is null)
        {
            return error;
        }

        if (!await services.GetRequiredService<IAuthorizationService>().AuthorizeAsync(caller, CommonPermissions.EditContent, latest))
        {
            return NotAllowedMessage;
        }

        if (!ProductChangeService.HasPart(type, nameof(VendorPart)))
        {
            return $"Nothing was changed: the product type '{latest.ContentType}' has no Vendor part, so its products can't be sold for a vendor. Add the part to the content type first.";
        }

        var vendorId = ReadString(arguments, "vendorId");
        Vendor vendor = null;

        if (vendorId is not null && (vendor = await services.GetRequiredService<IVendorStore>().FindByIdAsync(vendorId, cancellationToken)) is null)
        {
            return $"Nothing was changed: no vendor has the id '{vendorId}'. Use listRecords with the kind vendor to find it.";
        }

        var (item, published, saveError) = await products.SaveAsync(caller, latest, ReadBool(arguments, "publish") == true, version =>
            version.Alter<VendorPart>(part => part.VendorId = vendor?.ItemId));

        if (item is null)
        {
            return saveError;
        }

        return Json(new
        {
            contentItemId = item.ContentItemId,
            product = item.DisplayText,
            vendorId = vendor?.ItemId,
            vendor = vendor?.Name,
            vendorStatus = vendor is null ? null : ToCamel(vendor.Status.ToString()),
            published,
            message = (vendor is null ? "The product is sold as the store's own" : $"The product is sold for {vendor.Name}")
                + (published ? "; the change was published." : "; the change was saved in a draft."),
        });
    }

    private static bool? ReadBool(AIFunctionArguments arguments, string name)
        => bool.TryParse(ReadString(arguments, name), out var value) ? value : null;
}
