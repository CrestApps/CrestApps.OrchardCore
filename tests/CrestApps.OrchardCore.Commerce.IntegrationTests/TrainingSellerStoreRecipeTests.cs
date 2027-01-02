using System.Net;

namespace CrestApps.OrchardCore.Commerce.IntegrationTests;

/// <summary>
/// A fresh parent tenant after the 'Training site seller store' recipe sells a training site in test mode.
/// </summary>
public sealed class TrainingSellerStoreRecipeTests : IClassFixture<TrainingSellerStoreRecipeTests.TrainingSellerStore>
{
    private readonly TrainingSellerStore _store;

    public TrainingSellerStoreRecipeTests(TrainingSellerStore store)
    {
        _store = store;
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ABoughtSite_SellsCourses_WithinTheLimitsOfItsPlan()
    {
        // Arrange
        using var customer = await _store.CreateCustomerAsync();

        // Act
        var plans = await customer.GetStringAsync("plans", Token);
        var checkoutId = await ParentStoreFixture.ChooseSiteAsync(customer, "riverside", SellerRecipeFixture.PlanIds[0]);
        var (status, body) = await ParentStoreFixture.BeginPaymentAsync(customer, checkoutId);
        Assert.True(status == HttpStatusCode.OK, body);
        var job = await _store.FinishAsync(customer, checkoutId);
        await _store.RunProvisioningAsync();
        var child = await _store.FindChildAsync(job);

        // Assert
        Assert.Contains("Starter", plans, StringComparison.Ordinal);
        Assert.NotNull(child);
        var limits = child.Entry.Plan.Limits;
        Assert.Equal((3L, 100L, 10L), (limits["Staff"], limits["Learners"], limits["PublishedCourses"]));

        using var visitor = await _store.Host.CreateClientAsync(new UriBuilder(child.Address) { Port = _store.Host.BaseAddress.Port }.Uri, cancellationToken: Token);
        Assert.Contains("Our courses", await visitor.GetStringAsync("", Token), StringComparison.Ordinal);
    }

    /// <summary>
    /// A store made by the 'Training site seller store' recipe.
    /// </summary>
    public sealed class TrainingSellerStore() : SellerRecipeFixture("CrestApps.OrchardCore.Learning.Business", "TrainingSellerStore");
}
