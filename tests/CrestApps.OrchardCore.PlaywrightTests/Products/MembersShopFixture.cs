using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing;

namespace CrestApps.OrchardCore.PlaywrightTests.Products;

/// <summary>
/// A tenant with the products of <see cref="MembersShop"/> and one member, shared by the journeys of a class: none of them
/// changes it.
/// </summary>
public sealed class MembersShopFixture : IAsyncLifetime
{
    /// <summary>
    /// The user name of the member, who signs in with the password in <see cref="TestSiteLogin"/>.
    /// </summary>
    public const string Member = "mia";

    private readonly SiteFixture _site;

    /// <summary>
    /// Initializes a new instance of the <see cref="MembersShopFixture"/> class.
    /// </summary>
    /// <param name="site">The hosted site.</param>
    public MembersShopFixture(SiteFixture site)
    {
        _site = site;
    }

    /// <summary>
    /// Gets the shop, or <see langword="null"/> when there is no browser or the tests drive a running site.
    /// </summary>
    public TestTenant Tenant { get; private set; }

    /// <inheritdoc/>
    public async ValueTask InitializeAsync()
    {
        if (_site.SkipReason is not null || _site.Host is null)
        {
            return;
        }

        var shop = await _site.Host.CreateTenantAsync(OrchardTestHost.BlankRecipe, MembersShop.Features);
        await _site.Host.RunRecipeAsync(shop.Name, MembersShop.CreateRecipe());
        await _site.Host.InTenantAsync(shop.Name, services => OrchardTestHost.CreateUserAsync(services, Member, MembersShop.MemberRole));

        Tenant = shop;
    }

    /// <inheritdoc/>
    public ValueTask DisposeAsync()
        => ValueTask.CompletedTask;
}
