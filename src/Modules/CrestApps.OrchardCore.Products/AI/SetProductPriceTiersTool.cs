using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.Products.Services;
using CrestApps.OrchardCore.Products.ViewModels;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;
using OrchardCore.Security.Permissions;
using OrchardCore.Security.Services;

namespace CrestApps.OrchardCore.Products.AI;

/// <summary>
/// Sets a product's volume discounts (from a quantity on, a percentage off each unit), its discounts by role, and the
/// fewest, most and pack size a cart can hold of it, with the Product part editor's rules (<see cref="ProductPartRules"/>).
/// Stricter than the editor, which drops a row it can't use: a discount row that is not valid is refused, and a role must be
/// one of the site's roles but Anonymous (the editor offers only those). A list replaces the old one; a field left out
/// keeps its value. It needs <c>EditContent</c> on the product, and publishes the change unless asked to save a draft.
/// </summary>
internal sealed class SetProductPriceTiersTool : ProductsAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "setProductPriceTiers";

    private const string AnonymousRole = "Anonymous";

    private static readonly JsonElement _jsonSchema = Schema($$"""
        {
          "type": "object",
          "properties": {
            "contentItemId": { "type": "string", "description": "The product's content item id, from listProducts." },
            "priceTiers": {
              "type": "array",
              "description": "The volume discounts, replacing the old ones; an empty list removes them. From minQuantity units on, each unit costs percentOff less.",
              "items": {
                "type": "object",
                "properties": {
                  "minQuantity": { "type": "integer", "description": "The quantity the discount starts at, 2 or more." },
                  "percentOff": { "type": "number", "description": "The percentage off, above 0 and up to 100." }
                },
                "required": ["minQuantity", "percentOff"],
                "additionalProperties": false
              }
            },
            "roleDiscounts": {
              "type": "array",
              "description": "The discounts buyers in a role get, such as Wholesale, replacing the old ones; an empty list removes them.",
              "items": {
                "type": "object",
                "properties": {
                  "role": { "type": "string", "description": "The role's name; not Anonymous, because the discount is for signed-in buyers." },
                  "percentOff": { "type": "number", "description": "The percentage off, above 0 and up to 100." }
                },
                "required": ["role", "percentOff"],
                "additionalProperties": false
              }
            },
            "minQuantity": { "type": ["integer", "null"], "description": "The fewest units a cart can hold, 1 or more. null for one." },
            "maxQuantity": { "type": ["integer", "null"], "description": "The most units a cart can hold, 1 or more and not below minQuantity. null for the store's limit." },
            "quantityStep": { "type": ["integer", "null"], "description": "The pack size: the quantity has to be a multiple of it. null for one." },
            "publish": { "type": "boolean", "description": "{{PublishDescription}}" }
          },
          "required": ["contentItemId"],
          "additionalProperties": false
        }
        """);

    private static readonly string[] _fields = ["priceTiers", "roleDiscounts", "minQuantity", "maxQuantity", "quantityStep"];

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Sets a product's volume discounts (from a quantity on, a percentage off each unit), its discounts by role (such as Wholesale), and the fewest, most and pack size a cart can hold of it. A list replaces the old one; fields left out keep their values. Publishes the change unless asked to save a draft.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => null;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var (latest, _, error) = await LoadProductAsync(services, ReadString(arguments, "contentItemId"));

        if (latest is null)
        {
            return error;
        }

        if (!await IsAuthorizedAsync(services, caller, CommonPermissions.EditContent, latest))
        {
            return NotAllowedMessage;
        }

        if (!_fields.Any(field => Has(arguments, field)))
        {
            return "Nothing was changed: give priceTiers, roleDiscounts, minQuantity, maxQuantity or quantityStep.";
        }

        var stored = GetPart<ProductPart>(latest) ?? new ProductPart();
        var tiers = (stored.PriceTiers ?? []).Select(tier => new ProductPriceTierViewModel { MinQuantity = tier.MinQuantity, PercentOff = tier.PercentOff }).ToList();
        var roles = (stored.RoleDiscounts ?? []).Select(entry => new ProductRoleDiscountViewModel { Role = entry.Role, PercentOff = entry.PercentOff }).ToList();

        if (Has(arguments, "priceTiers"))
        {
            if (ReadRows(arguments, "priceTiers", out var rows) is { } rowsError)
            {
                return rowsError;
            }

            tiers = [.. rows.Select(row => new ProductPriceTierViewModel { MinQuantity = ReadRowInt(row, "minQuantity"), PercentOff = ReadRowDecimal(row, "percentOff") })];

            if (tiers.Exists(tier => tier.MinQuantity is null || tier.PercentOff is null) || !ProductPartRules.ArePriceTiersValid(tiers))
            {
                return "Nothing was changed: each volume discount needs a minQuantity of 2 or more and a percentOff above 0 and up to 100.";
            }
        }

        if (Has(arguments, "roleDiscounts"))
        {
            if (ReadRows(arguments, "roleDiscounts", out var rows) is { } rowsError)
            {
                return rowsError;
            }

            roles = [.. rows.Select(row => new ProductRoleDiscountViewModel { Role = row.TryGetProperty("role", out var role) ? ToText(role) : null, PercentOff = ReadRowDecimal(row, "percentOff") })];

            if (roles.Exists(entry => entry.Role is null || entry.PercentOff is null) || !ProductPartRules.AreRoleDiscountsValid(roles))
            {
                return "Nothing was changed: each role discount needs a role and a percentOff above 0 and up to 100.";
            }

            if (await CheckRolesAsync(services, roles) is { } roleError)
            {
                return roleError;
            }
        }

        var minQuantity = stored.MinQuantity;
        var maxQuantity = stored.MaxQuantity;
        var quantityStep = stored.QuantityStep;

        foreach (var field in new[] { "minQuantity", "maxQuantity", "quantityStep" }.Where(field => Has(arguments, field)))
        {
            var value = ReadInt(arguments, field);

            if (value is null && ReadJson(arguments, field) is not null)
            {
                return $"Nothing was changed: {field} must be a whole number, or null for none.";
            }

            switch (field)
            {
                case "minQuantity":
                    minQuantity = value;
                    break;
                case "maxQuantity":
                    maxQuantity = value;
                    break;
                default:
                    quantityStep = value;
                    break;
            }
        }

        switch (ProductPartRules.CheckQuantities(minQuantity, maxQuantity, quantityStep))
        {
            case ProductQuantityProblem.BelowOne:
                return "Nothing was changed: minQuantity, maxQuantity and quantityStep have to be 1 or more.";
            case ProductQuantityProblem.MostBelowLeast:
                return "Nothing was changed: the most a buyer can buy (maxQuantity) can't be less than the least (minQuantity).";
        }

        var (item, published, saveError) = await SaveProductAsync(services, caller, latest, ReadBool(arguments, "publish") != false, version =>
            version.Alter<ProductPart>(part =>
            {
                part.PriceTiers = ProductPartRules.NormalizePriceTiers(tiers);
                part.RoleDiscounts = ProductPartRules.NormalizeRoleDiscounts(roles);
                ProductPartRules.ApplyQuantities(part, minQuantity, maxQuantity, quantityStep);
            }));

        if (item is null)
        {
            return saveError;
        }

        var saved = GetPart<ProductPart>(item);

        return Json(new
        {
            contentItemId = item.ContentItemId,
            title = item.DisplayText,
            priceTiers = saved.PriceTiers.Select(tier => new { minQuantity = tier.MinQuantity, percentOff = tier.PercentOff }),
            roleDiscounts = saved.RoleDiscounts.Select(entry => new { role = entry.Role, percentOff = entry.PercentOff }),
            minQuantity = saved.MinQuantity,
            maxQuantity = saved.MaxQuantity,
            quantityStep = saved.QuantityStep,
            published,
            message = published ? "The discounts and buying limits were saved and published." : "The discounts and buying limits were saved in a draft; they apply once the product is published.",
        });
    }

    // A role discount is for signed-in buyers in one of the site's roles, as the editor's role list offers.
    private static async Task<string> CheckRolesAsync(IServiceProvider services, List<ProductRoleDiscountViewModel> roles)
    {
        if (roles.Find(entry => string.Equals(entry.Role, AnonymousRole, StringComparison.OrdinalIgnoreCase)) is not null)
        {
            return "Nothing was changed: a role discount is for signed-in buyers, so it can't be for the Anonymous role.";
        }

        if (services.GetService<IRoleService>() is not { } roleService)
        {
            return null;
        }

        var names = (await roleService.GetRolesAsync()).Select(role => role.RoleName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var unknown = roles.Select(entry => entry.Role).FirstOrDefault(role => !names.Contains(role));

        return unknown is null
            ? null
            : $"Nothing was changed: the site has no role '{unknown}'. Roles: {string.Join(", ", names.Where(name => !string.Equals(name, AnonymousRole, StringComparison.OrdinalIgnoreCase)).Order(StringComparer.OrdinalIgnoreCase))}.";
    }

    private static string ReadRows(AIFunctionArguments arguments, string name, out List<JsonElement> rows)
    {
        rows = [];

        if (ReadJson(arguments, name) is not { } element)
        {
            return null;
        }

        if (element.ValueKind != JsonValueKind.Array || element.EnumerateArray().Any(row => row.ValueKind != JsonValueKind.Object))
        {
            return $"Nothing was changed: {name} must be a list of objects.";
        }

        rows = [.. element.EnumerateArray()];

        return null;
    }

    private static int? ReadRowInt(JsonElement row, string name)
        => row.TryGetProperty(name, out var value) && TryReadDecimal(value, out var number) && number == decimal.Truncate(number) && number >= int.MinValue && number <= int.MaxValue
            ? (int)number
            : null;

    private static decimal? ReadRowDecimal(JsonElement row, string name)
        => row.TryGetProperty(name, out var value) && TryReadDecimal(value, out var number) ? number : null;
}
