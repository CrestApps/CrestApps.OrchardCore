using System.Net;
using System.Security.Claims;
using System.Text;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Testing;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Commerce.IntegrationTests;

/// <summary>
/// A store where some products are for members: the catalog API and a grouped product's page show each caller the products
/// they may open, as the store's listing does.
/// </summary>
[Collection(CommerceApiCollection.Name)]
public sealed class MembersProductsTests
{
    private const string MemberRole = "Member";
    private const string GroupId = "group000000000000000000001";

    // The products by name. Those for members are first and in the middle, so a full page has to skip them.
    private static readonly (string Id, string Title, bool MembersOnly)[] _products =
    [
        ("lamp0000000000000000000001", "Lamp 1", true),
        ("lamp0000000000000000000002", "Lamp 2", false),
        ("lamp0000000000000000000003", "Lamp 3", true),
        ("lamp0000000000000000000004", "Lamp 4", false),
        ("lamp0000000000000000000005", "Lamp 5", false),
    ];

    private readonly CommerceApiFixture _fixture;

    public MembersProductsTests(CommerceApiFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task TheCatalogApi_ListsTheProductsItsCallerMayOpen()
    {
        // Arrange
        var tenant = await CreateStoreAsync();
        using var guest = await _fixture.CreateGuestClientAsync(tenant);

        // Act
        var first = await ListAsync(guest, "products?type=ShopProduct&sort=name&take=2");
        var second = await ListAsync(guest, "products?type=ShopProduct&sort=name&take=2&skip=2");
        var pastTheEnd = await ListAsync(guest, "products?type=ShopProduct&sort=name&take=2&skip=4");
        var everything = await ListAsMemberAsync(tenant);

        // Assert: a guest gets full pages of the products they may open, with a total of these.
        Assert.Equal((3, "Lamp 2, Lamp 4"), first);
        Assert.Equal((3, "Lamp 5"), second);
        Assert.Equal((3, ""), pastTheEnd);
        Assert.Equal((5, "Lamp 1, Lamp 2, Lamp 3, Lamp 4, Lamp 5"), everything);

        // Assert: the list agrees with each product's own address.
        foreach (var (id, _, membersOnly) in _products)
        {
            using var own = await guest.GetAsync($"api/commerce/v1/products/{id}", TestContext.Current.CancellationToken);

            Assert.Equal(membersOnly ? HttpStatusCode.NotFound : HttpStatusCode.OK, own.StatusCode);
        }
    }

    [Fact]
    public async Task AGroupedProductsPage_ShowsTheProductsItsVisitorMayOpen()
    {
        // Arrange
        var tenant = await CreateStoreAsync();
        using var guest = await _fixture.CreateGuestClientAsync(tenant);
        using var member = await _fixture.CreateUserClientAsync(tenant, "mia", MemberRole);

        // Act
        var guestPage = await guest.GetStringAsync($"Contents/ContentItems/{GroupId}", TestContext.Current.CancellationToken);
        var memberPage = await member.GetStringAsync($"Contents/ContentItems/{GroupId}", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["Lamp 2", "Lamp 4", "Lamp 5"], _products.Select(product => product.Title).Where(title => guestPage.Contains(title, StringComparison.Ordinal)));
        Assert.Equal(_products.Select(product => product.Title), _products.Select(product => product.Title).Where(title => memberPage.Contains(title, StringComparison.Ordinal)));
    }

    private Task<TestTenant> CreateStoreAsync()
        => _fixture.CreateTenantAsync(
            CreateRecipe(),
            "CrestApps.OrchardCore.ContentAccessControl",
            "CrestApps.OrchardCore.Products.Api",
            "CrestApps.OrchardCore.Carts",
            "OrchardCore.Contents",
            "OrchardCore.Title");

    private static async Task<(int Total, string Titles)> ListAsync(HttpClient client, string path)
        => Read(await client.GetStringAsync("api/commerce/v1/" + path, TestContext.Current.CancellationToken));

    // The endpoint itself, with the caller a member's bearer token signs in: the API takes no cookie.
    private Task<(int Total, string Titles)> ListAsMemberAsync(TestTenant tenant)
        => _fixture.InTenantAsync(tenant, async services =>
        {
            var endpoint = services.GetRequiredService<EndpointDataSource>().Endpoints
                .Single(endpoint => endpoint.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName == "ListProducts");
            using var body = new MemoryStream();
            var httpContext = new DefaultHttpContext
            {
                RequestServices = services,
                User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "mia"), new Claim(ClaimTypes.Role, MemberRole)], "Bearer")),
            };

            httpContext.Request.QueryString = new QueryString("?type=ShopProduct&sort=name&take=10");
            httpContext.Response.Body = body;
            await endpoint.RequestDelegate(httpContext);

            return Read(Encoding.UTF8.GetString(body.ToArray()));
        });

    private static (int Total, string Titles) Read(string json)
    {
        var page = JsonNode.Parse(json);

        return (page["total"].GetValue<int>(), string.Join(", ", page["items"].AsArray().Select(item => item["title"].GetValue<string>())));
    }

    private static JsonObject CreateRecipe()
        => new()
        {
            ["name"] = "MembersProducts",
            ["steps"] = new JsonArray(
                new JsonObject { ["name"] = "Roles", ["Roles"] = new JsonArray(new JsonObject { ["Name"] = MemberRole, ["Description"] = "People who joined.", ["Permissions"] = new JsonArray() }) },
                JsonNode.Parse("""
                    {
                      "name": "ContentDefinition",
                      "ContentTypes": [
                        {
                          "Name": "ShopProduct", "DisplayName": "Shop product", "Settings": { "ContentTypeSettings": { "Creatable": true, "Listable": true } },
                          "ContentTypePartDefinitionRecords": [
                            { "PartName": "TitlePart", "Name": "TitlePart", "Settings": {} },
                            { "PartName": "ProductPart", "Name": "ProductPart", "Settings": { "ProductPartSettings": { "Type": "Good", "DefaultCurrency": "USD", "SalesMode": "Purchasable", "PriceDisplay": "Show" } } },
                            { "PartName": "RolePickerPart", "Name": "RolePickerPart", "Settings": { "RolePickerPartSettings": { "AllowSelectMultiple": true }, "RolePickerPartContentAccessControlSettings": { "IsContentRestricted": true } } }
                          ]
                        },
                        {
                          "Name": "ShopSet", "DisplayName": "Shop set", "Settings": { "ContentTypeSettings": { "Creatable": true, "Listable": true } },
                          "ContentTypePartDefinitionRecords": [
                            { "PartName": "TitlePart", "Name": "TitlePart", "Settings": {} },
                            { "PartName": "ProductPart", "Name": "ProductPart", "Settings": { "ProductPartSettings": { "Type": "Good", "DefaultCurrency": "USD", "SalesMode": "Purchasable", "PriceDisplay": "Show" }, "ProductPageSettings": { "ShowDetails": true } } }
                          ]
                        }
                      ],
                      "ContentParts": []
                    }
                    """),
                new JsonObject
                {
                    ["name"] = "Content",
                    ["data"] = new JsonArray(
                    [
                        .. _products.Select(product => Item(product.Id, "ShopProduct", product.Title, new JsonObject
                        {
                            ["RolePickerPart"] = new JsonObject { ["RoleNames"] = product.MembersOnly ? new JsonArray(MemberRole) : new JsonArray() },
                        })),
                        Item(GroupId, "ShopSet", "Every light", new JsonObject
                        {
                            ["ProductGroupPart"] = new JsonObject { ["ProductIds"] = new JsonArray([.. _products.Select(product => JsonValue.Create(product.Id))]) },
                        }),
                    ]),
                }),
        };

    private static JsonObject Item(string id, string type, string title, JsonObject item)
    {
        item["ContentItemId"] = id;
        item["ContentItemVersionId"] = "v" + id[1..];
        item["ContentType"] = type;
        item["DisplayText"] = title;
        item["Latest"] = true;
        item["Published"] = true;
        item["CreatedUtc"] = "2026-10-01T12:00:00Z";
        item["ModifiedUtc"] = "2026-10-01T12:00:00Z";
        item["PublishedUtc"] = "2026-10-01T12:00:00Z";
        item["TitlePart"] = new JsonObject { ["Title"] = title };
        item["ProductPart"] = new JsonObject { ["Price"] = 20, ["Currency"] = "USD" };

        return item;
    }
}
