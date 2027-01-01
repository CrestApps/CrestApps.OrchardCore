using System.Net;
using CrestApps.Core;
using OrchardCore.Security.Permissions;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.ReferenceCompany.Tests;

/// <summary>
/// A site with the core layer only.
/// </summary>
public sealed class CoreLayerSite : ReferenceCompanySite
{
    protected override IReadOnlyList<string> Layers => [ReferenceLayers.Core];
}

public sealed class CoreLayerTests : IClassFixture<CoreLayerSite>
{
    private readonly CoreLayerSite _site;

    public CoreLayerTests(CoreLayerSite site)
    {
        _site = site;
    }

    [Fact]
    public async Task Site_HasThePeopleAndAccountsOfTheTables()
    {
        var state = await ReferenceCompany.ReadStateAsync(_site.Host, ReferenceCompanySite.Tenant, ReferenceLayers.Core);

        Assert.Equal(24, state["staff"].Count);
        Assert.Equal(40, state["accounts"].Count);
        Assert.Equal(60, state["contacts"].Count);
        Assert.Equal(60, state["customers"].Count);

        var manager = state["staff"][ReferenceId.For("staff", "bella-tran")];
        Assert.Equal(ReferenceId.For("staff", "victor-lindqvist"), manager["ManagerId"].GetValue<string>());
        Assert.Equal(ReferenceId.For("user", "bella.tran"), manager["UserId"].GetValue<string>());

        var contact = state["contacts"][ReferenceId.For("contact", "northwest-clinic-billing")];
        Assert.Equal(ReferenceId.For("account", "northwest-clinic"), contact["Account"].GetValue<string>());
        Assert.Equal(2, contact["Methods"].AsArray().Count);
    }

    [Fact]
    public async Task TwoSites_HaveTheSameState()
    {
        await using var other = await ReferenceCompanySite.StartAsync([ReferenceLayers.Core]);

        var first = await ReferenceCompany.ReadStateAsync(_site.Host, ReferenceCompanySite.Tenant, ReferenceLayers.Core);
        var second = await ReferenceCompany.ReadStateAsync(other, ReferenceCompanySite.Tenant, ReferenceLayers.Core);

        Assert.Equal(first.ToJson(), second.ToJson());
        Assert.Equal(first.ComputeHash(), second.ComputeHash());
    }

    [Theory]
    [InlineData("grace.holloway", "Admin/staff", "Admin/Features")]
    [InlineData("victor.lindqvist", "Admin/customers", "Admin/staff")]
    [InlineData("bella.tran", "Admin/customers", "Admin/staff")]
    [InlineData("paul.novak", "Admin/staff", "Admin/customers")]
    [InlineData("samir.patel", "Admin/customers", "Admin/staff")]
    [InlineData("marisol.vega", "Admin/customers", "Admin/Features")]
    [InlineData("ruben.castillo", "Admin/customers", "Admin/staff")]
    [InlineData("hannah.okafor", "Admin/staff", "Admin/customers")]
    public async Task Login_OpensItsOwnAreaAndIsRefusedAnother(string userName, string own, string other)
    {
        using var http = await _site.Host.CreateClientAsync(userName: userName, cancellationToken: TestContext.Current.CancellationToken);

        using var allowed = await http.GetAsync(own, TestContext.Current.CancellationToken);
        using var refused = await http.GetAsync(other, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);

        // A signed-in user without the permission is sent to the access denied page.
        Assert.Equal(HttpStatusCode.Redirect, refused.StatusCode);
        Assert.Contains("403", refused.Headers.Location?.ToString(), StringComparison.Ordinal);
    }
}
