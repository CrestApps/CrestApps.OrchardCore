using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Subscriptions.Core.Models;
using CrestApps.OrchardCore.Waivers.Models;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Commerce.IntegrationTests;

/// <summary>
/// A fresh parent tenant made into a store that sells sites by a recipe of this solution, and nothing else: the test
/// payment provider stands in for the Stripe keys, and mail goes to a folder.
/// </summary>
/// <param name="moduleId">The id of the module that has the recipe.</param>
/// <param name="recipeName">The name of the recipe.</param>
public abstract class SellerRecipeFixture(string moduleId, string recipeName) : ParentStoreFixture
{
    /// <summary>
    /// The ids of the plans of both recipes, from the cheapest.
    /// </summary>
    public static readonly string[] PlanIds = ["step1anstarter000000000000", "step1anstandard00000000000", "step1anprem1vm000000000000"];

    /// <summary>
    /// Runs the recipe, as the 'Recipes' page does.
    /// </summary>
    public Task RunSellerRecipeAsync()
        => Host.RunRecipeAsync(Store, new JsonObject
        {
            ["name"] = "RunSellerRecipe",
            ["steps"] = new JsonArray(new JsonObject
            {
                ["name"] = "Recipes",
                ["Values"] = new JsonArray(new JsonObject { ["ExecutionId"] = moduleId, ["Name"] = recipeName }),
            }),
        });

    /// <summary>
    /// Switches Stripe between its live and its test mode.
    /// </summary>
    /// <param name="isOn">Whether payments are for real money.</param>
    public Task SetLivePaymentsAsync(bool isOn)
        => Host.RunRecipeAsync(Store, new JsonObject
        {
            ["name"] = "StripeMode",
            ["steps"] = new JsonArray(new JsonObject { ["name"] = "StripeSettings", ["Settings"] = new JsonObject { ["IsLive"] = isOn } }),
        });

    /// <summary>
    /// Approves the texts the buyers accept, as they are.
    /// </summary>
    public Task ApproveTermsAsync()
        => InStoreAsync(async services =>
        {
            var documents = services.GetRequiredService<ICatalog<WaiverDocument>>();

            foreach (var document in await documents.GetAllAsync(TestContext.Current.CancellationToken))
            {
                document.Put(new SiteTermsMetadata { AskBuyers = true, ApprovedVersion = document.GetCurrentVersion().Number });
                await documents.UpdateAsync(document, TestContext.Current.CancellationToken);
            }

            return true;
        });

    /// <inheritdoc/>
    protected override async Task FillStoreAsync()
    {
        await RunSellerRecipeAsync();
        await Host.EnableFeaturesAsync(Store, CheckoutConstants.Features.TestProvider, "CrestApps.OrchardCore.PayLater", "OrchardCore.Email.Smtp");
        await Host.RunRecipeAsync(Store, new JsonObject
        {
            ["name"] = "PayLater",
            ["steps"] = new JsonArray(new JsonObject { ["name"] = "Settings", ["PayLaterSettings"] = new JsonObject { ["Enabled"] = true } }),
        });
    }
}
