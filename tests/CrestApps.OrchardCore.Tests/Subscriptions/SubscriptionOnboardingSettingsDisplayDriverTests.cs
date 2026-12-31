using System.Security.Claims;
using CrestApps.OrchardCore.Subscriptions.Core;
using CrestApps.OrchardCore.Subscriptions.Core.Models;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Drivers;
using CrestApps.OrchardCore.Subscriptions.Migrations;
using CrestApps.OrchardCore.Subscriptions.ViewModels;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Moq;
using OrchardCore.Data;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Entities;
using OrchardCore.Secrets;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.Subscriptions;

/// <summary>
/// The database sold sites are created on carries its credentials, so the editor keeps them encrypted, never shows
/// them back and lets only those who manage subscription settings change them.
/// </summary>
public sealed class SubscriptionOnboardingSettingsDisplayDriverTests
{
    private static readonly DatabaseProvider[] _providers =
    [
        new() { Name = "Sqlite", Value = "Sqlite", HasConnectionString = false, IsDefault = true },
        new() { Name = "Sql Server", Value = "SqlConnection", HasConnectionString = true },
        new() { Name = "Postgres", Value = "Postgres", HasConnectionString = true },
    ];

    private readonly EphemeralDataProtectionProvider _protection = new();
    private readonly SiteSettings _site = new() { IsReadOnly = false };

    [Fact]
    public async Task UpdateAsync_WithANewConnectionString_StoresItProtected()
    {
        // Arrange
        var settings = new SubscriptionOnboardingSettings();
        var context = UpdateContext(new SubscriptionOnboardingSettingsViewModel { DatabaseProvider = "Postgres", ConnectionString = new SecretInputViewModel { Value = " Host=db;Password=secret " } });

        // Act
        await Driver(authorized: true).UpdateAsync(_site, settings, context);

        // Assert
        Assert.True(context.Updater.ModelState.IsValid);
        Assert.Equal("Postgres", settings.DatabaseProvider);
        Assert.DoesNotContain("secret", settings.ProtectedConnectionString, StringComparison.Ordinal);
        Assert.Equal("Host=db;Password=secret", Unprotect(settings.ProtectedConnectionString));
    }

    /// <summary>
    /// Issue #1802: the upgrade of a store that sold sites turns on three of these settings, each once, and never one an
    /// operator changed. Saving the page for another setting changes none of them.
    /// </summary>
    [Theory]
    [InlineData(false, false, false, SoldSiteAddresses.None)]
    [InlineData(true, false, false, SoldSiteAddresses.ChosenPrefix)]
    [InlineData(false, true, false, SoldSiteAddresses.OwnDomain)]
    [InlineData(false, false, true, SoldSiteAddresses.PrefixOnStoreHost)]
    public async Task UpdateAsync_KeepsTheUpgradeFromTurningOn_OnlyWhatChanged(bool prefix, bool domains, bool storeHost, SoldSiteAddresses expected)
    {
        // Arrange
        var submitted = new SubscriptionOnboardingSettingsViewModel
        {
            AllowCustomPrefix = prefix,
            AllowCustomDomains = domains,
            AllowPrefixOnStoreHost = storeHost,
            ReservedHosts = "operator.example",
            Schema = "saas",
        };

        // Act
        await Driver(authorized: true).UpdateAsync(_site, new SubscriptionOnboardingSettings(), UpdateContext(submitted));

        // Assert
        Assert.Equal(expected, _site.GetOrCreate<OnboardingSettingsUpgrade>().Decided);
    }

    [Fact]
    public async Task UpdateAsync_WithABlankConnectionString_KeepsTheStoredOneForTheSameProvider()
    {
        // Arrange
        var stored = Protect("Host=db;Password=secret");
        var settings = new SubscriptionOnboardingSettings { DatabaseProvider = "Postgres", ProtectedConnectionString = stored };
        var context = UpdateContext(new SubscriptionOnboardingSettingsViewModel { DatabaseProvider = "Postgres", Schema = "saas" });

        // Act
        await Driver(authorized: true).UpdateAsync(_site, settings, context);

        // Assert
        Assert.True(context.Updater.ModelState.IsValid);
        Assert.Equal(stored, settings.ProtectedConnectionString);
        Assert.Equal("saas", settings.Schema);
    }

    [Fact]
    public async Task UpdateAsync_WhenTheProviderChangesWithoutAConnectionString_IsRefused()
    {
        // Arrange
        var stored = Protect("Host=db;Password=secret");
        var settings = new SubscriptionOnboardingSettings { DatabaseProvider = "Postgres", ProtectedConnectionString = stored };
        var context = UpdateContext(new SubscriptionOnboardingSettingsViewModel { DatabaseProvider = "SqlConnection" });

        // Act
        await Driver(authorized: true).UpdateAsync(_site, settings, context);

        // Assert
        Assert.False(context.Updater.ModelState.IsValid);
        Assert.Equal("Postgres", settings.DatabaseProvider);
        Assert.Equal(stored, settings.ProtectedConnectionString);
    }

    [Fact]
    public async Task UpdateAsync_WithAProviderOrchardCoreDoesNotOffer_IsRefused()
    {
        // Arrange
        var settings = new SubscriptionOnboardingSettings();
        var context = UpdateContext(new SubscriptionOnboardingSettingsViewModel { DatabaseProvider = "Oracle", ConnectionString = new SecretInputViewModel { Value = "Data Source=db" } });

        // Act
        await Driver(authorized: true).UpdateAsync(_site, settings, context);

        // Assert
        Assert.False(context.Updater.ModelState.IsValid);
        Assert.Null(settings.DatabaseProvider);
        Assert.Null(settings.ProtectedConnectionString);
    }

    [Fact]
    public async Task UpdateAsync_SwitchingToAProviderWithoutAConnectionString_DropsTheStoredOne()
    {
        // Arrange
        var settings = new SubscriptionOnboardingSettings { DatabaseProvider = "Postgres", ProtectedConnectionString = Protect("Host=db") };
        var context = UpdateContext(new SubscriptionOnboardingSettingsViewModel { DatabaseProvider = string.Empty });

        // Act
        await Driver(authorized: true).UpdateAsync(_site, settings, context);

        // Assert
        Assert.True(context.Updater.ModelState.IsValid);
        Assert.Null(settings.DatabaseProvider);
        Assert.Null(settings.ProtectedConnectionString);
    }

    [Fact]
    public async Task EditAndUpdate_WithoutThePermission_ShowAndChangeNothing()
    {
        // Arrange
        var settings = new SubscriptionOnboardingSettings();
        var context = UpdateContext(new SubscriptionOnboardingSettingsViewModel { DatabaseProvider = "Postgres", ConnectionString = new SecretInputViewModel { Value = "Host=db" } });
        var driver = Driver(authorized: false);

        // Act
        var updated = await driver.UpdateAsync(_site, settings, context);
        var edited = await driver.EditAsync(_site, settings, context);

        // Assert
        Assert.Null(updated);
        Assert.Null(edited);
        Assert.Null(settings.DatabaseProvider);
        Assert.Null(settings.ProtectedConnectionString);
    }

    private SubscriptionOnboardingSettingsDisplayDriver Driver(bool authorized)
    {
        var authorizationService = new Mock<IAuthorizationService>();
        authorizationService
            .Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ReturnsAsync(authorized ? AuthorizationResult.Success() : AuthorizationResult.Failed());

        var httpContextAccessor = new HttpContextAccessor
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity("Test")) },
        };

        return new SubscriptionOnboardingSettingsDisplayDriver(
            httpContextAccessor,
            authorizationService.Object,
            SecretServices.Create(_protection),
            _providers,
            new PassThroughStringLocalizer<SubscriptionOnboardingSettingsDisplayDriver>());
    }

    private static UpdateEditorContext UpdateContext(SubscriptionOnboardingSettingsViewModel submitted)
        => new(null, string.Empty, false, string.Empty, null, null, new FakeUpdateModel(submitted));

    private string Protect(string value)
        => _protection.CreateProtector(SubscriptionConstants.ProtectorPurposes.OnboardingConnectionString).Protect(value);

    private string Unprotect(string value)
        => _protection.CreateProtector(SubscriptionConstants.ProtectorPurposes.OnboardingConnectionString).Unprotect(value);
}
