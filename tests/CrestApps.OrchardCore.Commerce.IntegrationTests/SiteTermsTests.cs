using System.Net;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Parties;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Signatures.Models;
using CrestApps.OrchardCore.Subscriptions.Core;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Waivers.Models;
using CrestApps.OrchardCore.Waivers.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Users;
using OrchardCore.Users.Models;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Commerce.IntegrationTests;

/// <summary>
/// The terms the buyer of a site accepts: at checkout, again when a text changed, and approved before live sales.
/// </summary>
public sealed class SiteTermsTests : IClassFixture<ParentStoreFixture>, IAsyncLifetime
{
    private const string TermsId = "4terms00000000000000000001";
    private const string PrivacyId = "4terms00000000000000000002";

    private readonly ParentStoreFixture _store;

    public SiteTermsTests(ParentStoreFixture store)
    {
        _store = store;
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _store.Host.EnableFeaturesAsync(ParentStoreFixture.Store, SubscriptionConstants.Features.SiteTerms, "CrestApps.OrchardCore.Stripe");
        await SeedAsync(1, approvedVersion: null);
        await SetLivePaymentsAsync(isOn: false);
    }

    public ValueTask DisposeAsync()
        => ValueTask.CompletedTask;

    [Fact]
    public async Task ABuyer_AcceptsTheExactText_Once()
    {
        // Arrange
        using var customer = await _store.CreateCustomerAsync();

        // Act 1: a buyer who doesn't tick the box stays on the step.
        var form = await OpenSiteStepAsync(customer);
        Assert.Contains("The rules, version 1.", form.Html, StringComparison.Ordinal);
        using var refused = await customer.PostAsync(form.Action, new FormUrlEncodedContent(form.Fields), Token);
        Assert.Equal(HttpStatusCode.OK, refused.StatusCode);
        Assert.Contains("Read the texts and accept them to continue.", await refused.Content.ReadAsStringAsync(Token), StringComparison.Ordinal);

        // Act 2: they tick it and pay.
        CheckoutBrowser.Set(form.Fields, "Accept", "true");
        var payment = await CheckoutBrowser.PostAsync(customer, (form.Action, form.Fields));
        var checkoutId = payment.ToString().Split('/')[^2];
        var (status, body) = await ParentStoreFixture.BeginPaymentAsync(customer, checkoutId);
        Assert.True(status == HttpStatusCode.OK, body);
        var job = await _store.FinishAsync(customer, checkoutId);

        // Assert
        var signatures = await ListSignaturesAsync(job.OwnerId);
        Assert.Equal([PrivacyId, TermsId], signatures.Select(signature => signature.DocumentId).Order(StringComparer.Ordinal).Reverse());
        var terms = signatures.Single(signature => signature.DocumentId == TermsId);
        Assert.Equal((1, WaiverSignatureMethods.Click), (terms.VersionNumber, terms.Method));
        Assert.Equal(("<p>The rules, version 1.</p>", "I have read these texts and I accept them.", AssentMethod.Click), (terms.Evidence.DocumentText, terms.Evidence.ConsentText, terms.Evidence.Method));
        Assert.Equal(64, terms.Evidence.DocumentSha256.Length);

        // Act 3: the same customer buys another site, and reads what they accepted.
        var second = await OpenSiteStepAsync(customer);

        // Assert
        Assert.DoesNotContain(second.Fields, field => field.Key.EndsWith(".Accept", StringComparison.Ordinal));
        Assert.Contains("The rules, version 1.", await customer.GetStringAsync("site-terms", Token), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ANewVersion_AsksEverybodyWhoHasASiteAgain()
    {
        // Arrange
        using var customer = await _store.CreateCustomerAsync();
        var job = await BuyAsync(customer);
        await SeedAsync(2, approvedVersion: null);
        using var stranger = await _store.CreateCustomerAsync();
        var name = await _store.InStoreAsync(async services => ((User)await services.GetRequiredService<UserManager<IUser>>().FindByIdAsync(job.OwnerId)).UserName);

        // Act 1: they sign in again.
        using var again = await _store.Host.CreateClientAsync(_store.Address, name, cancellationToken: Token);
        using var mySites = await again.GetAsync("Admin/my-sites", Token);
        using var others = await stranger.GetAsync("Admin/my-sites", Token);

        // Assert 1
        Assert.Equal(HttpStatusCode.Redirect, mySites.StatusCode);
        Assert.StartsWith("/site-terms?returnUrl=", mySites.Headers.Location.ToString(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, others.StatusCode);

        // Act 2: a page that was open since before the text changed once more isn't taken.
        var html = await again.GetStringAsync(mySites.Headers.Location, Token);
        Assert.Contains("Our terms have changed", html, StringComparison.Ordinal);
        Assert.Contains("The rules, version 2.", html, StringComparison.Ordinal);
        var (action, fields) = TestForm.Read(html, "/site-terms");
        fields[fields.FindIndex(field => field.Key == "Accept")] = new("Accept", "true");
        await SeedAsync(3, approvedVersion: null);
        using var stale = await again.PostAsync(action, new FormUrlEncodedContent(fields), Token);
        var staleHtml = await stale.Content.ReadAsStringAsync(Token);
        Assert.Contains("A text changed while you read it.", staleHtml, StringComparison.Ordinal);

        // Act 3: they read the newest text and accept it.
        (action, fields) = TestForm.Read(staleHtml, "/site-terms");
        fields[fields.FindIndex(field => field.Key == "Accept")] = new("Accept", "true");
        using var accepted = await again.PostAsync(action, new FormUrlEncodedContent(fields), Token);

        // Assert 2
        Assert.Equal("/Admin/my-sites", accepted.Headers.Location.ToString());
        using var open = await again.GetAsync("Admin/my-sites", Token);
        Assert.Equal(HttpStatusCode.OK, open.StatusCode);
        Assert.Equal([1, 3], (await ListSignaturesAsync(job.OwnerId)).Where(signature => signature.DocumentId == TermsId).Select(signature => signature.VersionNumber).Order());
    }

    [Fact]
    public async Task UnapprovedTerms_KeepLiveSalesClosed()
    {
        // Arrange
        await SetLivePaymentsAsync(isOn: true);
        using var customer = await _store.CreateCustomerAsync();
        var checkoutId = await AcceptAsync(customer);

        // Act
        var refused = await ParentStoreFixture.BeginPaymentAsync(customer, checkoutId, payLater: true);
        var testPayment = await ParentStoreFixture.BeginPaymentAsync(customer, await AcceptAsync(customer));
        var publishedUnapproved = await PublishAgainAsync();
        await SeedAsync(1, approvedVersion: 1);
        var allowed = await ParentStoreFixture.BeginPaymentAsync(customer, await AcceptAsync(customer), payLater: true);
        var publishedApproved = await PublishAgainAsync();

        // Assert
        Assert.NotEqual(HttpStatusCode.OK, refused.Status);
        Assert.Contains("finished its terms", refused.Body, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, testPayment.Status);
        Assert.False(publishedUnapproved);
        Assert.True(allowed.Status == HttpStatusCode.OK, allowed.Body);
        Assert.True(publishedApproved);
    }

    private async Task<Subscriptions.Models.TenantProvisioningJob> BuyAsync(HttpClient customer)
    {
        var checkoutId = await AcceptAsync(customer);
        var (status, body) = await ParentStoreFixture.BeginPaymentAsync(customer, checkoutId);
        Assert.True(status == HttpStatusCode.OK, body);

        return await _store.FinishAsync(customer, checkoutId);
    }

    private static async Task<string> AcceptAsync(HttpClient customer)
    {
        var form = await OpenSiteStepAsync(customer);
        CheckoutBrowser.Set(form.Fields, "Accept", "true");

        return (await CheckoutBrowser.PostAsync(customer, (form.Action, form.Fields))).ToString().Split('/')[^2];
    }

    private static async Task<(string Html, string Action, List<KeyValuePair<string, string>> Fields)> OpenSiteStepAsync(HttpClient customer)
    {
        var address = "site" + Guid.NewGuid().ToString("N")[..8];
        var signup = await customer.GetStringAsync($"Subscription/Signup/{SoldSiteStore.PlanId}", Token);
        var step = await CheckoutBrowser.PostAsync(customer, TestForm.Read(signup, "/Subscription/Signup/"));
        var html = await customer.GetStringAsync(step, Token);
        var (action, fields) = TestForm.Read(html, "/Checkout/");

        CheckoutBrowser.Set(fields, "SiteTitle", "Riverside Training");
        CheckoutBrowser.Set(fields, "Address", address);
        CheckoutBrowser.Set(fields, "AdminEmail", address + "@example.com");

        return (html, action, fields);
    }

    private Task<IReadOnlyList<WaiverSignature>> ListSignaturesAsync(string userId)
        => _store.InStoreAsync(services => services.GetRequiredService<IWaiverSignatureService>().ListForAsync(new PartyRef(PartyKinds.User, userId), Token));

    // Publishes the plan again, which sells on, and says whether that went through.
    private Task<bool> PublishAgainAsync()
        => _store.InStoreAsync(async services =>
        {
            var contentManager = services.GetRequiredService<IContentManager>();
            var plan = await contentManager.GetAsync(SoldSiteStore.PlanId, VersionOptions.DraftRequired);
            await contentManager.UpdateAsync(plan);

            if (await contentManager.PublishAsync(plan))
            {
                return true;
            }

            // As the content editor does.
            await services.GetRequiredService<ISession>().CancelAsync();

            return false;
        });

    private Task SetLivePaymentsAsync(bool isOn)
        => RunStepAsync(new JsonObject { ["name"] = "StripeSettings", ["Settings"] = new JsonObject { ["IsLive"] = isOn } });

    private Task SeedAsync(int versions, int? approvedVersion)
        => RunStepAsync(new JsonObject
        {
            ["name"] = "WaiverDocuments",
            ["Documents"] = new JsonArray(
                Document(TermsId, "Terms of service", "The rules", versions, approvedVersion),
                Document(PrivacyId, "Privacy notice", "Your data", 1, approvedVersion is null ? null : 1)),
        });

    private static JsonObject Document(string id, string name, string text, int versions, int? approvedVersion)
        => new()
        {
            ["ItemId"] = id,
            ["Name"] = name,
            ["SignatureMethods"] = "Click",
            ["AskOnlyWhereNeeded"] = true,
            ["Versions"] = new JsonArray([.. Enumerable.Range(1, versions).Select(number => (JsonNode)new JsonObject
            {
                ["Number"] = number,
                ["Body"] = $"<p>{text}, version {number}.</p>",
                ["RequiresResign"] = true,
                ["PublishedUtc"] = "2027-01-01T00:00:00Z",
            })]),
            ["Properties"] = new JsonObject { ["SiteTermsMetadata"] = new JsonObject { ["AskBuyers"] = true, ["ApprovedVersion"] = approvedVersion } },
        };

    private Task RunStepAsync(JsonObject step)
        => _store.Host.RunRecipeAsync(ParentStoreFixture.Store, new JsonObject { ["name"] = "SiteTerms", ["steps"] = new JsonArray(step) });
}
