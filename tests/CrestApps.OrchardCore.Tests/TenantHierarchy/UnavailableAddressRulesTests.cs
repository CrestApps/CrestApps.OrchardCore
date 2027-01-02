using CrestApps.OrchardCore.TenantHierarchy.Core.Guards;
using CrestApps.OrchardCore.TenantHierarchy;
using Microsoft.AspNetCore.Http;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Models;

namespace CrestApps.OrchardCore.Tests.TenantHierarchy;

public sealed class UnavailableAddressRulesTests
{
    private static readonly ShellSettings _parent = TestShellSettings.Parent("firm");
    private static readonly ShellSettings _child = TestShellSettings.Child("acme", _parent);

    private static readonly ShellSettings[] _tenants =
    [
        TestShellSettings.Default(),
        _parent,
        _child,
        WithHost(TestShellSettings.Ordinary("blog"), "blog.example.com"),
    ];

    [Theory]
    [InlineData(TenantState.Running, null)]
    [InlineData(TenantState.Disabled, UnavailableSiteState.Suspended)]
    [InlineData(TenantState.Uninitialized, UnavailableSiteState.BeingCreated)]
    [InlineData(TenantState.Initializing, UnavailableSiteState.BeingCreated)]
    [InlineData(TenantState.Invalid, UnavailableSiteState.NotFound)]
    public void AChild_IsDescribedByItsState(TenantState state, UnavailableSiteState? expected)
    {
        // Arrange
        var child = TestShellSettings.Child("state", _parent);
        child.State = state;

        // Act
        var site = UnavailableAddressRules.Find("state.firm.platform.com", [_parent, child], "https");

        // Assert
        Assert.Equal(expected, site?.State);
    }

    [Fact]
    public void OnlyASuspendedChildOfARunningParent_LeadsItsOwnerToTheParent()
    {
        // Arrange
        var child = TestShellSettings.Child("owned", _parent);
        child[TenantHierarchyConstants.SettingsKeys.EntryId] = "entry 1";
        child.State = TenantState.Disabled;
        var offline = TestShellSettings.Parent("firm");
        offline.State = TenantState.Disabled;

        // Act
        var suspended = UnavailableAddressRules.Find("owned.firm.platform.com", [_parent, child], "https");
        var withoutParent = UnavailableAddressRules.Find("owned.firm.platform.com", [offline, child], "https");
        child[TenantHierarchyConstants.SettingsKeys.Maintenance] = bool.TrueString;
        var maintained = UnavailableAddressRules.Find("owned.firm.platform.com", [_parent, child], "https");

        // Assert
        Assert.Equal("https://firm.platform.com/site-owner/entry%201", suspended.OwnerUrl);
        Assert.Equal(new UnavailableSite(UnavailableSiteState.Suspended), withoutParent);
        Assert.Equal(new UnavailableSite(UnavailableSiteState.Maintenance), maintained);
    }

    [Theory]
    [InlineData("fr-CA,fr;q=0.8,en;q=0.5", "fr")]
    [InlineData("de;q=0.2,en-US;q=0.9", "en-US")]
    [InlineData("es", "es-MX")]
    [InlineData("ja", null)]
    [InlineData("", null)]
    public void ThePage_IsInALanguageTheReaderPrefers(string accepted, string expected)
    {
        // Arrange
        var request = new DefaultHttpContext().Request;
        request.Headers.AcceptLanguage = accepted;

        // Act + Assert
        Assert.Equal(expected, UnavailableAddressMiddleware.ChooseCulture(request, ["en-US", "fr", "es-MX", "de"]));
    }

    [Theory]
    [InlineData("acme.firm.platform.com")]
    [InlineData("ACME.Firm.Platform.com")]
    [InlineData("firm.platform.com")]
    [InlineData("acme.firm.platform.com:8443")]
    public void HostOfAHierarchyTenant_IsAHierarchyAddress(string host)
    {
        // Act
        var result = IsHierarchyAddress(host, _tenants);

        // Assert
        Assert.True(result);
    }

    [Fact]
    public void AddressUnderAParent_WithNoTenant_IsAHierarchyAddress()
    {
        // Act: a removed child leaves its address under the parent host.
        var result = IsHierarchyAddress("removed-client.firm.platform.com", _tenants);

        // Assert
        Assert.True(result);
    }

    [Theory]
    [InlineData("platform.com")]
    [InlineData("localhost")]
    [InlineData("blog.example.com")]
    [InlineData("notfirm.platform.com")]
    [InlineData("firm.platform.com.evil.example")]
    [InlineData("")]
    [InlineData(null)]
    public void OtherHosts_AreNotHierarchyAddresses(string host)
    {
        // Act
        var result = IsHierarchyAddress(host, _tenants);

        // Assert
        Assert.False(result);
    }

    [Fact]
    public void AddressUnderAChild_IsNotAHierarchyAddress()
    {
        // Act: only a parent owns the addresses under its host.
        var result = IsHierarchyAddress("deeper.acme.firm.platform.com", [_child]);

        // Assert
        Assert.False(result);
    }

    [Fact]
    public void HostWithAPort_MatchesOnlyThatPort()
    {
        // Arrange
        var parent = WithHost(TestShellSettings.Parent("ported"), "ported.localhost:5000");

        // Act + Assert
        Assert.True(IsHierarchyAddress("ported.localhost:5000", [parent]));
        Assert.True(IsHierarchyAddress("client.ported.localhost:5000", [parent]));
        Assert.False(IsHierarchyAddress("ported.localhost:5001", [parent]));
        Assert.False(IsHierarchyAddress("client.ported.localhost", [parent]));
    }

    [Fact]
    public void DefaultTenantHost_IsNeverAHierarchyAddress()
    {
        // Arrange: even a Default tenant marked as part of a hierarchy keeps its own address.
        var platform = WithHost(TestShellSettings.Default(), "platform.com");

        // Act
        var result = IsHierarchyAddress("platform.com", [platform]);

        // Assert
        Assert.False(result);
    }

    // Whether the host, and no tenant, answers for an address while every tenant is offline.
    private static bool IsHierarchyAddress(string host, IEnumerable<ShellSettings> tenants)
        => UnavailableAddressRules.Find(
            host,
            tenants.Select(tenant => new ShellSettings(tenant) { State = TenantState.Disabled }),
            "https") is not null;

    private static ShellSettings WithHost(ShellSettings settings, string host)
    {
        settings.RequestUrlHost = host;

        return settings;
    }
}
