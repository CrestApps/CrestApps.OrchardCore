using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Subscriptions.Core;
using CrestApps.OrchardCore.Subscriptions.Core.Models;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Playwright;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.PlaywrightTests.Subscriptions;

/// <summary>
/// A subscriber moves to a dearer plan and pays the difference, chooses a cheaper one that waits for the end of the paid
/// period and takes that back, and is told when their card is refused. Staff do the same from the agreement.
/// </summary>
public sealed class ChangePlanJourneyTests
{
    private const string Basic = "journeyplan000000000000001";
    private const string Pro = "journeyplan000000000000002";
    private const string Light = "journeyplan000000000000003";
    private const string Declined = "journeyplan000000000000004";

    private readonly SiteFixture _site;

    public ChangePlanJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task ASubscriber_ChangesPlan_AndTakesAWaitingChangeBack(string viewportName)
    {
        // Arrange
        await using var page = await OpenSiteAsync(viewportName, signedIn: false);
        var name = "member" + Guid.NewGuid().ToString("N")[..8];
        var ownerId = await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, services => OrchardTestHost.CreateUserAsync(services, name));
        await CreateAsync(ownerId);
        await page.SignInAsync(name, TestSiteLogin.Password);
        await page.GotoAsync("account/subscriptions");
        await CheckAsync(page, "account-subscriptions-change-plan");

        // Act 1: the plans.
        await page.Page.GetByRole(AriaRole.Link, new() { Name = "Change the plan of Makers basic" }).ClickAsync();
        await Expect(page.Page.GetByText("Current plan")).ToBeVisibleAsync();
        await CheckAsync(page, "change-plan-choose");
        await CheckInDarkAsync(page, "change-plan-choose-dark");

        // Act 2: a dearer one.
        await page.Page.GetByRole(AriaRole.Link, new() { Name = "Choose Makers pro" }).ClickAsync();
        await Expect(page.Page.GetByText("Already paid and not used")).ToBeVisibleAsync();
        await CheckAsync(page, "change-plan-review-now");
        await CheckInDarkAsync(page, "change-plan-review-now-dark");
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Confirm and pay" }).ClickAsync();

        // Assert 2
        await Expect(page.Page.GetByText("The plan is changed to 'Makers pro'.")).ToBeVisibleAsync();
        await Expect(page.Page.GetByText("Makers pro", new() { Exact = true })).ToBeVisibleAsync();

        // Act 3: a cheaper one.
        await page.Page.GetByRole(AriaRole.Link, new() { Name = "Change the plan of Makers pro" }).ClickAsync();
        await page.Page.GetByRole(AriaRole.Link, new() { Name = "Choose Makers light" }).ClickAsync();
        await Expect(page.Page.GetByText("when the period that is already paid ends")).ToBeVisibleAsync();
        await CheckAsync(page, "change-plan-review-later");
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Confirm the change" }).ClickAsync();

        // Assert 3
        await Expect(page.Page.GetByText("Changes to 'Makers light' on")).ToBeVisibleAsync();
        await CheckAsync(page, "account-subscriptions-plan-waiting");

        // Act 4: it is taken back.
        await page.Page.GetByRole(AriaRole.Link, new() { Name = "Change the plan of Makers pro" }).ClickAsync();
        await CheckAsync(page, "change-plan-waiting");
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Keep the current plan" }).ClickAsync();

        // Assert 4
        await Expect(page.Page.GetByText("The plan is 'Makers pro' and no change is waiting.")).ToBeVisibleAsync();
        await Expect(page.Page.GetByText("Changes to 'Makers light' on")).ToHaveCountAsync(0);

        // Act 5: a plan whose payment is refused.
        await page.Page.GetByRole(AriaRole.Link, new() { Name = "Change the plan of Makers pro" }).ClickAsync();
        await page.Page.GetByRole(AriaRole.Link, new() { Name = "Choose Makers studio" }).ClickAsync();
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Confirm and pay" }).ClickAsync();

        // Assert 5
        await Expect(page.Page.GetByText("The card was refused, so nothing was changed.")).ToBeVisibleAsync();
        await CheckAsync(page, "change-plan-refused");
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task Staff_ChangeAPlanFromTheAgreement(string viewportName)
    {
        // Arrange
        await using var page = await OpenSiteAsync(viewportName, signedIn: true);
        var id = await CreateAsync(ownerId: null);
        await page.GotoAsync($"Admin/subscription-agreements/Detail/{id}");

        // Act
        await page.Page.GetByRole(AriaRole.Link, new() { Name = "Change plan" }).ClickAsync();
        await Expect(page.Page.GetByText("Current plan")).ToBeVisibleAsync();
        await CheckAsync(page, "agreement-change-plan-choose");
        await page.Page.GetByRole(AriaRole.Link, new() { Name = "Choose Makers light" }).ClickAsync();
        await CheckAsync(page, "agreement-change-plan-review");
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Confirm the change" }).ClickAsync();

        // Assert
        await Expect(page.Page.GetByRole(AriaRole.Alert).GetByText("The plan changes to 'Makers light' at the end of the paid period.")).ToBeVisibleAsync();
        await Expect(page.Page.GetByText("Next plan")).ToBeVisibleAsync();
        await CheckAsync(page, "agreement-plan-waiting");

        // The plan says which plans a subscriber can change to.
        await page.GotoAsync($"Admin/Contents/ContentItems/{Basic}/Edit");
        await Expect(page.Page.GetByLabel("Plan group")).ToHaveValueAsync("Makers");
        await page.ScreenshotAsync("plan-group-editor");
    }

    private static ILocatorAssertions Expect(ILocator locator)
        => Assertions.Expect(locator);

    private static async Task CheckInDarkAsync(SitePage page, string name)
    {
        await page.Page.EmulateMediaAsync(new() { ColorScheme = ColorScheme.Dark });
        await page.Page.ReloadAsync();
        await CheckAsync(page, name);
        await page.Page.EmulateMediaAsync(new() { ColorScheme = ColorScheme.Light });
        await page.Page.ReloadAsync();
    }

    private static async Task CheckAsync(SitePage page, string name)
    {
        var accessibility = await page.CheckAccessibilityAsync();
        var ux = await page.CheckUxAsync();
        await page.ScreenshotAsync(name);

        PageAssert.NoFindings(name, page, accessibility, ux);
    }

    private Task<string> CreateAsync(string ownerId)
        => JourneySubscriptions.CreateAsync(_site.Host, "Makers basic", SubscriptionStatus.Active, (subscription, _) =>
        {
            subscription.OwnerId = ownerId ?? subscription.OwnerId;
            subscription.BilledOffline = false;
            subscription.ProviderKey = "test";
            subscription.ProviderSubscriptionId = "test_sub_" + Guid.NewGuid().ToString("N")[..8];
            subscription.ReferenceType = SubscriptionCheckout.ReferenceType;
            subscription.ReferenceId = Basic;
            subscription.Amount = 25m;
            subscription.NextBillingUtc = subscription.CurrentPeriodEndUtc;
        });

    private async Task<SitePage> OpenSiteAsync(string viewportName, bool signedIn)
    {
        if (_site.Host is null)
        {
            Assert.Skip("The journey seeds its subscription in the hosted site.");
        }

        await JourneySubscriptions.SetUpAsync(_site.Host);
        await _site.Host.EnableFeaturesAsync(ShellSettings.DefaultShellName, CheckoutConstants.Features.TestProvider);
        await _site.Host.RunRecipeAsync(ShellSettings.DefaultShellName, CreatePlans());

        return await _site.OpenAsync(Viewport.Named(viewportName), signedIn);
    }

    private static JsonObject CreatePlans()
        => new()
        {
            ["name"] = "JourneyPlans",
            ["steps"] = new JsonArray(
                new JsonObject
                {
                    ["name"] = "ContentDefinition",
                    ["ContentTypes"] = new JsonArray(new JsonObject
                    {
                        ["Name"] = "JourneyPlan",
                        ["DisplayName"] = "Journey plan",
                        ["Settings"] = new JsonObject { ["ContentTypeSettings"] = new JsonObject { ["Creatable"] = true, ["Listable"] = true, ["Stereotype"] = "Subscription" } },
                        ["ContentTypePartDefinitionRecords"] = new JsonArray([.. new[] { "TitlePart", "ProductPart", nameof(SubscriptionPart) }.Select(part => new JsonObject { ["PartName"] = part, ["Name"] = part, ["Settings"] = new JsonObject() })]),
                    }),
                    ["ContentParts"] = new JsonArray(),
                },
                new JsonObject
                {
                    ["name"] = "content",
                    ["data"] = new JsonArray(
                        CreatePlan(Light, "Makers light", 10m, 1),
                        CreatePlan(Basic, "Makers basic", 25m, 2),
                        CreatePlan(Pro, "Makers pro", 60m, 3),
                        CreatePlan(Declined, "Makers studio", 90.02m, 4)),
                }),
        };

    private static JsonObject CreatePlan(string id, string title, decimal price, int sort)
        => new()
        {
            ["ContentType"] = "JourneyPlan",
            ["ContentItemId"] = id,
            ["ContentItemVersionId"] = id.Replace("plan", "pver", StringComparison.Ordinal),
            ["DisplayText"] = title,
            ["Latest"] = true,
            ["Published"] = true,
            ["TitlePart"] = new JsonObject { ["Title"] = title },
            ["ProductPart"] = new JsonObject { ["Price"] = price, ["Currency"] = "USD" },
            [nameof(SubscriptionPart)] = new JsonObject { ["BillingDuration"] = 1, ["DurationType"] = "Month", ["PlanGroup"] = "Makers", ["Sort"] = sort },
        };
}
