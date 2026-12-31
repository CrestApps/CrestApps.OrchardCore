using System.Globalization;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Theming;

namespace CrestApps.OrchardCore.PlaywrightTests.Products;

/// <summary>
/// A shop of 30 products, by name, with a listing of 12 to a page at <c>/shop</c> and one with a "Load more" button
/// at <c>/more</c>. Eight products, spread over every page, are for members only: every one of the brand Fabrikam, which
/// are also the dearest.
/// </summary>
internal static class MembersShop
{
    public const string MemberRole = "Member";
    public const string MembersBrand = "Fabrikam";
    public const int Products = 30;
    public const int MembersProducts = 8;

    public static readonly string[] Features =
    [
        ThemingConstants.CrestAppsThemeId,
        "CrestApps.OrchardCore.ContentAccessControl",
        "CrestApps.OrchardCore.Products.Listing",
        "OrchardCore.Autoroute",
        "OrchardCore.ContentFields",
        "OrchardCore.Contents",
        "OrchardCore.ContentTypes",
        "OrchardCore.Title",
    ];

    public static JsonObject CreateRecipe()
        => new()
        {
            ["name"] = "MembersShop",
            ["steps"] = new JsonArray(
                new JsonObject { ["name"] = "Themes", ["Site"] = ThemingConstants.CrestAppsThemeId },
                new JsonObject { ["name"] = "Settings", ["SiteName"] = "Contoso Outdoors", ["LoginSettings"] = new JsonObject { ["UseSiteTheme"] = true } },
                new JsonObject { ["name"] = "Roles", ["Roles"] = new JsonArray(new JsonObject { ["Name"] = MemberRole, ["Description"] = "People who joined.", ["Permissions"] = new JsonArray() }) },
                JsonNode.Parse("""
                    {
                      "name": "ContentDefinition",
                      "ContentTypes": [{
                        "Name": "ShopProduct", "DisplayName": "Shop product", "Settings": { "ContentTypeSettings": { "Creatable": true, "Listable": true } },
                        "ContentTypePartDefinitionRecords": [
                          { "PartName": "TitlePart", "Name": "TitlePart", "Settings": {} },
                          { "PartName": "AutoroutePart", "Name": "AutoroutePart", "Settings": {} },
                          { "PartName": "ProductPart", "Name": "ProductPart", "Settings": { "ProductPartSettings": { "Type": "Good", "DefaultCurrency": "USD", "SalesMode": "ListingOnly", "PriceDisplay": "Show" } } },
                          { "PartName": "ShopProduct", "Name": "ShopProduct", "Settings": {} },
                          { "PartName": "RolePickerPart", "Name": "RolePickerPart", "Settings": { "RolePickerPartSettings": { "AllowSelectMultiple": true }, "RolePickerPartContentAccessControlSettings": { "IsContentRestricted": true } } }
                        ]
                      }],
                      "ContentParts": [{
                        "Name": "ShopProduct", "Settings": {},
                        "ContentPartFieldDefinitionRecords": [
                          { "FieldName": "TextField", "Name": "Brand", "Settings": { "ContentPartFieldSettings": { "DisplayName": "Brand" }, "ProductAttributeSettings": { "Filterable": true, "ShowOnCard": true } } }
                        ]
                      }]
                    }
                    """),
                new JsonObject
                {
                    ["name"] = "Content",
                    ["data"] = new JsonArray([.. Enumerable.Range(1, Products).Select(Product), Listing("Shop", "Pages"), Listing("More", "LoadMore")]),
                }),
        };

    // Every fourth one, from the second, is for members only.
    private static JsonObject Product(int number)
    {
        var membersOnly = number % 4 == 2;
        var title = string.Create(CultureInfo.InvariantCulture, $"Lantern {number:D2}");
        var created = new DateTime(2026, 10, 1, 12, 0, 0, DateTimeKind.Utc).AddDays(number).ToString("O", CultureInfo.InvariantCulture);

        return Item("ShopProduct", title, created, new JsonObject
        {
            ["AutoroutePart"] = new JsonObject { ["Path"] = title.ToLowerInvariant().Replace(' ', '-') },
            ["ProductPart"] = new JsonObject { ["Price"] = membersOnly ? 500 + number : 10 + number, ["Currency"] = "USD", ["Sku"] = string.Create(CultureInfo.InvariantCulture, $"LAN-{number:D2}") },
            ["ShopProduct"] = new JsonObject { ["Brand"] = new JsonObject { ["Text"] = membersOnly ? MembersBrand : number % 2 == 0 ? "Contoso" : "Northwind" } },
            ["RolePickerPart"] = new JsonObject { ["RoleNames"] = membersOnly ? new JsonArray(MemberRole) : new JsonArray() },
        });
    }

    private static JsonObject Listing(string title, string paging)
        => Item("ProductListing", title, "2026-10-01T12:00:00Z", new JsonObject
        {
            ["AutoroutePart"] = new JsonObject { ["Path"] = title.ToLowerInvariant() },
            ["ProductListingPart"] = new JsonObject
            {
                ["ContentTypes"] = new JsonArray("ShopProduct"),
                ["AutomaticFacets"] = true,
                ["AutomaticSorts"] = true,
                ["DefaultSort"] = "name",
                ["AllowViewSwitching"] = true,
                ["PageSizes"] = new JsonArray(12, 24),
                ["DefaultPageSize"] = 12,
                ["EnableKeywordSearch"] = true,
                ["Paging"] = paging,
            },
        });

    private static JsonObject Item(string type, string title, string createdUtc, JsonObject item)
    {
        item["ContentItemId"] = Guid.NewGuid().ToString("N")[..26];
        item["ContentItemVersionId"] = Guid.NewGuid().ToString("N")[..26];
        item["ContentType"] = type;
        item["DisplayText"] = title;
        item["Latest"] = true;
        item["Published"] = true;
        item["CreatedUtc"] = createdUtc;
        item["ModifiedUtc"] = createdUtc;
        item["PublishedUtc"] = createdUtc;
        item["TitlePart"] = new JsonObject { ["Title"] = title };

        return item;
    }
}
