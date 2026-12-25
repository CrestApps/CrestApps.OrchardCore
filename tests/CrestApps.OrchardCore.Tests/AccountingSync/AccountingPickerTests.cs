using CrestApps.OrchardCore.AccountingSync.Drivers;
using CrestApps.OrchardCore.AccountingSync.Endpoints;
using CrestApps.OrchardCore.AccountingSync.Models;
using CrestApps.OrchardCore.AccountingSync.Services;
using Moq;

namespace CrestApps.OrchardCore.Tests.AccountingSync;

/// <summary>
/// The accounting settings and mappings pick the package's records from the package once it is chosen and set up, and
/// keep typed ids otherwise.
/// </summary>
public sealed class AccountingPickerTests
{
    [Fact]
    public async Task FindSearch_IsTheChosenPackagesSearch_OnlyWhenItIsReady()
    {
        // Arrange
        var searchable = Provider("Searchable", notReady: null, searchable: true);
        var unready = Provider("Unready", notReady: "Choose the connection.", searchable: true);
        var plain = Provider("Plain", notReady: null, searchable: false);
        IAccountingProvider[] providers = [searchable.Object, unready.Object, plain.Object];

        // Act
        var found = await AccountingRecordSearchEndpoints.FindSearchAsync(providers, new AccountingSyncSettings { ProviderName = "Searchable" }, TestContext.Current.CancellationToken);
        var notReady = await AccountingRecordSearchEndpoints.FindSearchAsync(providers, new AccountingSyncSettings { ProviderName = "Unready" }, TestContext.Current.CancellationToken);
        var notSearchable = await AccountingRecordSearchEndpoints.FindSearchAsync(providers, new AccountingSyncSettings { ProviderName = "Plain" }, TestContext.Current.CancellationToken);
        var none = await AccountingRecordSearchEndpoints.FindSearchAsync(providers, new AccountingSyncSettings(), TestContext.Current.CancellationToken);

        // Assert
        Assert.Same(searchable.Object, found);
        Assert.Null(notReady);
        Assert.Null(notSearchable);
        Assert.Null(none);
    }

    [Theory]
    [InlineData(" Account:a1 ", "typed", "Account:a1")]
    [InlineData("", "typed", "typed")]
    [InlineData(null, "typed", "typed")]
    public void PickedOrTyped_PrefersThePickedRecord(string picked, string typed, string expected)
        => Assert.Equal(expected, AccountingMappingDisplayDriver.PickedOrTyped(picked, typed));

    private static Mock<IAccountingProvider> Provider(string name, string notReady, bool searchable)
    {
        var provider = new Mock<IAccountingProvider>();

        provider.SetupGet(candidate => candidate.Name).Returns(name);
        provider.Setup(candidate => candidate.GetNotReadyReasonAsync(It.IsAny<CancellationToken>())).ReturnsAsync(notReady);

        if (searchable)
        {
            provider.As<IAccountingRecordSearch>();
        }

        return provider;
    }
}
