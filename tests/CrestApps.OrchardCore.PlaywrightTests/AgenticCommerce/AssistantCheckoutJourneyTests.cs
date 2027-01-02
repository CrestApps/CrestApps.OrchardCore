using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using CrestApps.OrchardCore.Accounts.B2B;
using CrestApps.OrchardCore.PlaywrightTests.Accounts;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using CrestApps.OrchardCore.Users;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.PlaywrightTests.AgenticCommerce;

/// <summary>
/// A shopper with no account buys through an assistant (#1787). An outside assistant, connected to the store's MCP server
/// without signing in, starts the checkout; the shopper opens the link it gives in their own browser, continues and pays.
/// The link opened by anyone else after that shows nothing of the checkout.
/// </summary>
public sealed class AssistantCheckoutJourneyTests
{
    private const string SiteTheme = "CrestApps.OrchardCore.CrestAppsTheme";

    // A protocol revision whose clients keep a session with the server.
    private const string ProtocolVersion = "2025-06-18";

    private static readonly string[] _features =
    [
        "CrestApps.OrchardCore.Checkout.TestProvider",
        "CrestApps.OrchardCore.Products.Listing",
        "CrestApps.OrchardCore.Products.Feeds",
        "CrestApps.OrchardCore.AgenticCommerce",
        "CrestApps.OrchardCore.AI.Agent",
        "CrestApps.OrchardCore.AI.Mcp.Server",
        "CrestApps.OrchardCore.AI.WebMcp",
        "CrestApps.OrchardCore.Memberships",
        SiteTheme,
    ];

    private static readonly SemaphoreSlim _setUp = new(1, 1);
    private static TestTenant _store;

    private readonly SiteFixture _site;

    public AssistantCheckoutJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task AVisitor_PaysThroughTheAssistantsLink_AndNobodyElseCanOpenIt(string viewportName)
    {
        // Arrange
        if (_site.SkipReason is not null || _site.Host is null)
        {
            Assert.Skip(_site.SkipReason ?? "The journey sets up a store of its own on the hosted site.");
        }

        var viewport = Viewport.Named(viewportName);
        var store = await GetStoreAsync();
        var link = await AskTheAssistantToBuyAsync(store);

        await using var shopper = await _site.OpenAsync(store.BaseAddress, viewport);
        await using var other = await _site.OpenAsync(store.BaseAddress, viewport);

        // Act 1: the shopper opens the link and continues, with the keyboard.
        await shopper.GotoAsync(link);
        await Assertions.Expect(Heading(shopper)).ToHaveTextAsync("Continue your checkout");
        await CheckAsync(shopper, "assistant-checkout-continue");

        var proceed = shopper.Page.GetByRole(AriaRole.Button, new() { Name = "Continue", Exact = true });

        await proceed.FocusAsync();
        Assert.Equal(1, await PressTwiceAsync(shopper, proceed));

        // Assert 1: the checkout is theirs, and the link shows nobody else anything of it.
        await Assertions.Expect(shopper.Page).ToHaveURLAsync(new Regex("/Checkout/[^/]+", RegexOptions.IgnoreCase));
        await Assertions.Expect(shopper.Page.Locator("#Contact_Name")).ToBeVisibleAsync();

        await other.GotoAsync(link);
        await Assertions.Expect(Heading(other)).ToHaveTextAsync("This checkout can't be opened here");
        await Assertions.Expect(other.Page.GetByRole(AriaRole.Button, new() { Name = "Continue", Exact = true })).ToHaveCountAsync(0);
        await CheckAsync(other, "assistant-checkout-elsewhere");

        // Act 2: the shopper gives their details and pays.
        await FillContactAsync(shopper);
        await ContinueAsync(shopper, "#Shipping_Address_Country");

        await FillAddressAsync(shopper);
        await ContinueAsync(shopper, "input[name='Shipping.RateId']");

        await shopper.Page.Locator("input[name='Shipping.RateId']").First.CheckAsync();
        await ContinueAsync(shopper, "input[name='checkout-payment-method']");
        await PayAsync(shopper, "assistant-checkout-paid");

        // Assert 2: the order is placed, and the link tells another browser only that.

        await other.GotoAsync(link);
        await Assertions.Expect(Heading(other)).ToHaveTextAsync("Your order has been placed");
        await Assertions.Expect(other.Page.Locator("body")).Not.ToContainTextAsync("Sam Shopper");
        await CheckAsync(other, "assistant-checkout-placed-elsewhere");
    }

    /// <summary>
    /// A customer who is signed in buys a membership through the assistant of the store's own page (WebMCP). The checkout
    /// is theirs from the start, so the link opens it at once; the order is in their account and the membership is given.
    /// </summary>
    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task ACustomer_BuysAMembershipThroughTheStoresOwnPage(string viewportName)
    {
        // Arrange
        if (_site.SkipReason is not null || _site.Host is null)
        {
            Assert.Skip(_site.SkipReason ?? "The journey sets up a store of its own on the hosted site.");
        }

        var store = await GetStoreAsync();
        var userName = "customer" + Guid.NewGuid().ToString("N")[..8];

        await _site.Host.InTenantAsync(store.Name, services => OrchardTestHost.CreateUserAsync(services, userName));

        await using var shopper = await _site.OpenAsync(store.BaseAddress, Viewport.Named(viewportName));
        await shopper.SignInAsync(userName, TestSiteLogin.Password);

        // Act
        await shopper.GotoAsync("shop");
        await shopper.GotoAsync(await AskThePagesAssistantToBuyAsync(shopper, "MEMBER-ANNUAL"));
        await FillContactAsync(shopper);
        await ContinueAsync(shopper, "input[name='checkout-payment-method']");
        await PayAsync(shopper, "assistant-checkout-membership-paid");

        // Assert
        await shopper.GotoAsync("account/orders");
        await CheckAsync(shopper, "assistant-checkout-my-orders");
        await Assertions.Expect(shopper.Page.Locator("main a[href*='/account/orders/']:visible")).ToHaveCountAsync(1);

        await shopper.GotoAsync("members/trail-guide");
        await Assertions.Expect(Heading(shopper)).ToHaveTextAsync("Members' Trail Guide: Five Quiet Routes");
    }

    /// <summary>
    /// A buyer of a business account continues a checkout an outside assistant started. Signed in, they buy for the account:
    /// the checkout asks what the account's orders are asked, and the approval this one needs reaches the account's admin.
    /// </summary>
    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task ABusinessBuyer_ContinuesTheAssistantsCheckout_ForTheirAccount(string viewportName)
    {
        // Arrange
        if (_site.SkipReason is not null || _site.Host is null)
        {
            Assert.Skip(_site.SkipReason ?? "The journey sets up a store of its own on the hosted site.");
        }

        var store = await GetStoreAsync();

        await _site.Host.EnableFeaturesAsync(store.Name, UsersConstants.Feature.Account, B2BAccountsConstants.Feature);

        var account = await BusinessAccount.CreateAsync(_site, monthlyBudget: 1m, store.Name);
        var link = await AskTheAssistantToBuyAsync(store);

        await using var buyer = await _site.OpenAsync(store.BaseAddress, Viewport.Named(viewportName));
        await buyer.SignInAsync(account.BuyerName, TestSiteLogin.Password);

        // Act 1: they continue it, and give their details.
        await buyer.GotoAsync(link);
        await buyer.Page.GetByRole(AriaRole.Button, new() { Name = "Continue", Exact = true }).ClickAsync();
        await Assertions.Expect(buyer.Page).ToHaveURLAsync(new Regex("/Checkout/[^/]+", RegexOptions.IgnoreCase), new() { Timeout = 60_000 });
        await buyer.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await Assertions.Expect(buyer.Page.Locator("main")).ToContainTextAsync("Business account");
        await buyer.ScreenshotAsync("assistant-checkout-business");
        await FillContactAsync(buyer);
        await ContinueAsync(buyer, "#Shipping_Address_Country");
        await FillAddressAsync(buyer);
        await ContinueAsync(buyer, "input[name='Shipping.RateId']");
        await buyer.Page.Locator("input[name='Shipping.RateId']").First.CheckAsync();
        await ContinueAsync(buyer, "[name$='PurchaseOrderNumber']");

        // Assert 1
        await Assertions.Expect(buyer.Page.GetByText("You're ordering for Fabrikam Ltd.")).ToBeVisibleAsync();
        await Assertions.Expect(buyer.Page.Locator(".alert-warning")).ToContainTextAsync("it takes Fabrikam Ltd past its monthly budget of $1");
        await CheckAsync(buyer, "assistant-checkout-business-step");

        // Act 2: they ask for the approval.
        await buyer.Page.GetByLabel("Ask for approval").CheckAsync();
        await ContinueAsync(buyer, ".alert-info");
        await Assertions.Expect(buyer.Page.Locator("main")).ToContainTextAsync("Sent for approval.");

        // Assert 2: the account's admin finds the order waiting.
        await using var admin = await _site.OpenAsync(store.BaseAddress, Viewport.Named(viewportName));
        await admin.SignInAsync(account.AdminName, TestSiteLogin.Password);
        await admin.GotoAsync("account/business");
        await Assertions.Expect(admin.Page.Locator(".card.border-warning")).ToContainTextAsync("1 order waiting for your approval");
        await CheckAsync(admin, "assistant-checkout-business-admin");
    }

    // Presses Continue with the keyboard, clicks it again while the answer is on its way, and returns how often it was sent.
    private static async Task<int> PressTwiceAsync(SitePage page, ILocator button)
    {
        var box = await button.BoundingBoxAsync();
        var sent = 0;
        var isSent = new TaskCompletionSource();
        var goOn = new TaskCompletionSource();

        await page.Page.RouteAsync("**/agentic-commerce/continue/**", async route =>
        {
            if (route.Request.Method == "POST" && Interlocked.Increment(ref sent) == 1)
            {
                isSent.SetResult();
                await goOn.Task;
            }

            await route.ContinueAsync();
        });

        var pressed = page.Page.Keyboard.PressAsync("Enter");

        await isSent.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        await page.Page.Mouse.ClickAsync(box.X + (box.Width / 2), box.Y + (box.Height / 2));
        goOn.SetResult();
        await pressed;
        await Assertions.Expect(page.Page).ToHaveURLAsync(new Regex("/Checkout/[^/]+", RegexOptions.IgnoreCase), new() { Timeout = 60_000 });
        await page.Page.UnrouteAllAsync();

        return sent;
    }

    private static ILocator Heading(SitePage page)
        => page.Page.Locator("h1:visible");

    // Presses Continue and waits for what the next step, or the same one with more to choose, asks for.
    private static async Task ContinueAsync(SitePage page, string next)
    {
        await page.Page.Locator("#checkout-submit").ClickAsync();
        await page.Page.Locator(next).First.WaitForAsync(new() { State = WaitForSelectorState.Attached, Timeout = 60_000 });
    }

    private static async Task FillContactAsync(SitePage page)
    {
        await page.Page.Locator("#Contact_Name").FillAsync("Sam Shopper");
        await page.Page.Locator("#Contact_Email").FillAsync("sam.shopper@example.com");
    }

    private static async Task FillAddressAsync(SitePage page)
    {
        // The country lays the address out again, with its own regions: what is typed before that would be lost.
        await page.Page.Locator("#Shipping_Address_Country").SelectOptionAsync("US");
        await page.Page.Locator("select[name='Shipping.Address.Region']").WaitForAsync();
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await page.Page.Locator("#Shipping_Address_Name").FillAsync("Sam Shopper");
        await page.Page.Locator("#Shipping_Address_AddressLine1").FillAsync("500 Pine St");
        await page.Page.Locator("#Shipping_Address_City").FillAsync("Seattle");
        await page.Page.Locator("select[name='Shipping.Address.Region']").SelectOptionAsync("WA");
        await page.Page.Locator("#Shipping_Address_PostalCode").FillAsync("98101");
    }

    private static async Task PayAsync(SitePage page, string screenshot)
    {
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Pay now", Exact = true }).ClickAsync();

        await Assertions.Expect(page.Page).ToHaveURLAsync(new Regex("confirmation", RegexOptions.IgnoreCase), new() { Timeout = 60_000 });
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await page.ScreenshotAsync(screenshot);
        Assert.Empty(page.Problems);
    }

    private static async Task CheckAsync(SitePage page, string screenshot)
    {
        await page.ScreenshotAsync(screenshot);

        PageAssert.NoFindings(screenshot, page, await page.CheckAccessibilityAsync(), await page.CheckUxAsync());
    }

    // A store with the sample products, whose MCP server lets assistants that don't sign in search it and start a checkout.
    // Both widths buy from the same one.
    private async Task<TestTenant> GetStoreAsync()
    {
        await _setUp.WaitAsync(TestContext.Current.CancellationToken);

        try
        {
            if (_store is null)
            {
                var store = await _site.Host.CreateTenantAsync(OrchardTestHost.BlankRecipe, _features);

                await _site.Host.InTenantAsync(store.Name, services => OrchardTestHost.RunHarvestedRecipeAsync(services, "ProductListingStore"));
                await _site.Host.InTenantAsync(store.Name, services => OrchardTestHost.RunHarvestedRecipeAsync(services, "MembershipsSample"));
                await _site.Host.RunRecipeAsync(store.Name, new JsonObject
                {
                    ["name"] = "AssistantCheckoutStore",
                    ["steps"] = new JsonArray(
                        new JsonObject
                        {
                            ["name"] = "Themes",
                            ["Site"] = SiteTheme,
                        },
                        new JsonObject
                        {
                            ["name"] = "Settings",
                            ["McpServerSettings"] = new JsonObject
                            {
                                ["AuthenticationType"] = "None",
                                ["Tools"] = new JsonArray("searchStoreProducts", "startStoreCheckout"),
                            },
                            ["WebMcpSettings"] = new JsonObject
                            {
                                ["Tools"] = new JsonArray("startStoreCheckout"),
                                ["EnableOnFrontEndPages"] = true,
                                ["EnableStorefrontTools"] = true,
                            },
                        }),
                });

                _store = store;
            }

            return _store;
        }
        finally
        {
            _setUp.Release();
        }
    }

    // What a browser's own assistant does on the page the customer has open: it calls the tool the page offers it.
    private static async Task<string> AskThePagesAssistantToBuyAsync(SitePage page, string item)
    {
        var answer = await page.Page.EvaluateAsync<string>(
            """
            async item => {
                const script = [...document.querySelectorAll('script[type="application/json"]')].find(entry => entry.textContent.includes('invokeUrlTemplate'));
                const config = JSON.parse(script.textContent);
                const response = await fetch(config.invokeUrlTemplate.replace('{name}', 'startStoreCheckout'), {
                    method: 'POST',
                    headers: { 'content-type': 'application/json', [config.antiforgeryHeaderName]: config.antiforgeryToken },
                    body: JSON.stringify({ items: [{ id: item, quantity: 1 }] }),
                });

                return await response.text();
            }
            """,
            item);
        var link = Regex.Match(answer, "https?://[^\"\\\\\\s]+/continue/[^\"\\\\\\s]+");

        Assert.True(link.Success, answer);

        return link.Value;
    }

    // What an assistant does for "buy me the overshirt": it finds the product and starts a checkout for it.
    private static async Task<string> AskTheAssistantToBuyAsync(TestTenant store)
    {
        using var assistant = new HttpClient { BaseAddress = store.BaseAddress };

        await StartSessionAsync(assistant);

        var found = await CallToolAsync(assistant, "searchStoreProducts", new JsonObject { ["query"] = "overshirt" });
        var item = found["products"][0]["variants"][0]["id"].GetValue<string>();
        var checkout = await CallToolAsync(assistant, "startStoreCheckout", new JsonObject
        {
            ["items"] = new JsonArray(new JsonObject { ["id"] = item, ["quantity"] = 1 }),
        });

        return checkout["checkout_url"].GetValue<string>();
    }

    // The handshake a client with a session starts with, as most assistants do. The server keeps its calls apart from the
    // requests that carry them.
    private static async Task StartSessionAsync(HttpClient assistant)
    {
        assistant.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        assistant.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));

        using var started = await PostAsync(assistant, new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = 1,
            ["method"] = "initialize",
            ["params"] = new JsonObject
            {
                ["protocolVersion"] = ProtocolVersion,
                ["capabilities"] = new JsonObject(),
                ["clientInfo"] = new JsonObject
                {
                    ["name"] = "Journey assistant",
                    ["version"] = "1.0",
                },
            },
        });

        assistant.DefaultRequestHeaders.Add("Mcp-Session-Id", started.Headers.GetValues("Mcp-Session-Id").Single());
        assistant.DefaultRequestHeaders.Add("Mcp-Protocol-Version", ProtocolVersion);

        using var ready = await PostAsync(assistant, new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["method"] = "notifications/initialized",
        });
    }

    private static async Task<JsonNode> CallToolAsync(HttpClient assistant, string tool, JsonObject arguments)
    {
        using var answer = await PostAsync(assistant, new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = 2,
            ["method"] = "tools/call",
            ["params"] = new JsonObject
            {
                ["name"] = tool,
                ["arguments"] = arguments,
            },
        });
        var body = await answer.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        // The server answers with one server-sent event, or with plain JSON.
        var json = body.Split('\n').LastOrDefault(line => line.StartsWith("data:", StringComparison.Ordinal)) is { } data ? data[5..] : body;
        var text = JsonNode.Parse(json)?["result"]?["content"]?[0]?["text"]?.GetValue<string>();

        Assert.True(text?.StartsWith('{') == true, $"{tool} answered: {text ?? body}");

        return JsonNode.Parse(text);
    }

    private static async Task<HttpResponseMessage> PostAsync(HttpClient assistant, JsonObject message)
    {
        var response = await assistant.PostAsJsonAsync("mcp", message, TestContext.Current.CancellationToken);

        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        return response;
    }
}
