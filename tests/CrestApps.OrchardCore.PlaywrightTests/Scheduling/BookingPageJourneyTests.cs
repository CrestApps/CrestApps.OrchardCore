using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Scheduling;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.PlaywrightTests.Scheduling;

/// <summary>
/// The public booking page: a customer picks a time and books, and one who made too many bookings keeps the page and what
/// they typed, while other visitors of the same address still book. The browser reaches the site from its own machine, as
/// visitors do behind a reverse proxy there whose forwarded address no one applied (#1789).
/// </summary>
public sealed class BookingPageJourneyTests
{
    private const string BookingPath = "book/journey-consultation";
    private const int BookingsAnHour = 10;

    private static readonly SemaphoreSlim _setUp = new(1, 1);
    private static bool _isSetUp;

    private readonly SiteFixture _site;

    public BookingPageJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task ACustomerWhoMadeTooManyBookings_KeepsThePage_AndOtherVisitorsStillBook(string viewportName)
    {
        // Arrange: a signed-in customer has bookings of their own to spend, whatever ran before.
        if (_site.Host is null)
        {
            Assert.Skip("The journey seeds its appointment type in the hosted site.");
        }

        var viewport = Viewport.Named(viewportName);

        await using var customer = await _site.OpenAsync(viewport, signedIn: false);
        await SetUpAsync();

        var userName = "booker" + Guid.NewGuid().ToString("N")[..8];
        var email = userName + "@example.com";
        await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, services => OrchardTestHost.CreateUserAsync(services, userName));
        await customer.SignInAsync(userName, TestSiteLogin.Password);

        // Act 1: the customer books, up to the limit.
        var day = await GetDayAsync();
        await OpenAsync(customer, day);
        await CheckAsync(customer, "booking-page");

        for (var i = 0; i < BookingsAnHour; i++)
        {
            await BookAsync(customer, day, time: i, email);
            await Expect(customer.Page).ToHaveURLAsync(new Regex("/book/manage/"));
        }

        await CheckAsync(customer, "booking-made");

        // Act 2: and once more.
        var refused = await BookAsync(customer, day, time: BookingsAnHour, email);

        // Assert: the page says the time isn't booked and when to try again, and keeps what was typed. The refusal's status is
        // the only problem.
        Assert.Equal(429, refused.Status);
        Assert.NotNull(await refused.HeaderValueAsync("retry-after"));
        await Expect(customer.Page.Locator(".alert-danger")).ToContainTextAsync("Your time isn't booked");
        await Expect(customer.Page.Locator("#CustomerName")).ToHaveValueAsync("Ana Reyes");
        await Expect(customer.Page.Locator("#CustomerEmail")).ToHaveValueAsync(email);
        await Expect(customer.Page.Locator("#Notes")).ToHaveValueAsync("My left knee.");
        await Expect(customer.Page.Locator("input[name='Start']:checked")).ToHaveCountAsync(1);
        Assert.Equal([$"response: POST {refused.Url}: 429"], customer.Problems);
        customer.ClearProblems();
        await CheckAsync(customer, "booking-limit-reached");

        await customer.Page.EmulateMediaAsync(new() { ColorScheme = ColorScheme.Dark });
        await Expect(customer.Page.Locator("html")).ToHaveAttributeAsync("data-bs-theme", "dark");

        // The buttons' colors change over a moment; they are read once that ended.
        await customer.Page.WaitForFunctionAsync("() => document.getAnimations().length === 0");
        await CheckAsync(customer, "booking-limit-reached-dark");

        // Assert 2: a visitor who comes from the same address books.
        await using var visitor = await _site.OpenAsync(viewport, signedIn: false);
        await BookAsync(visitor, day, time: 0, "guest-" + email);
        await Expect(visitor.Page).ToHaveURLAsync(new Regex("/book/manage/"));
        await CheckAsync(visitor, "booking-other-visitor");
    }

    private static ILocatorAssertions Expect(ILocator locator)
        => Assertions.Expect(locator);

    private static IPageAssertions Expect(IPage page)
        => Assertions.Expect(page);

    private static async Task OpenAsync(SitePage page, string day)
    {
        var response = await page.GotoAsync($"{BookingPath}?date={day}");

        Assert.True(response?.Ok, $"The booking page answered {response?.Status}.");
    }

    // Books an open time of the day through the form, a different one each time since a customer books a time only once, and
    // returns the answer to the post.
    private static async Task<IResponse> BookAsync(SitePage page, string day, int time, string email)
    {
        await OpenAsync(page, day);
        await page.Page.Locator("label[for^='slot-']").Nth(time).ClickAsync();
        await page.Page.GetByLabel("Name").FillAsync("Ana Reyes");
        await page.Page.GetByLabel("Email").FillAsync(email);
        await page.Page.GetByLabel("Notes").FillAsync("My left knee.");

        var answer = await page.Page.RunAndWaitForResponseAsync(
            () => page.Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Book", Exact = true }).ClickAsync(),
            response => response.Request.Method == "POST");

        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        return answer;
    }

    private static async Task CheckAsync(SitePage page, string name)
    {
        var accessibility = await page.CheckAccessibilityAsync();
        var ux = await page.CheckUxAsync();
        await page.ScreenshotAsync(name);

        PageAssert.NoFindings(name, page, accessibility, ux);
    }

    // A day soon, on which the doctor works whatever day of the week it is.
    private Task<string> GetDayAsync()
        => _site.Host.InTenantAsync(ShellSettings.DefaultShellName, services =>
            Task.FromResult(services.GetRequiredService<global::OrchardCore.Modules.IClock>().UtcNow.AddDays(3).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));

    // An appointment type with room for every booking of the run, enabled and seeded once.
    private async Task SetUpAsync()
    {
        await _setUp.WaitAsync(TestContext.Current.CancellationToken);

        try
        {
            if (_isSetUp)
            {
                return;
            }

            await _site.Host.EnableFeaturesAsync(ShellSettings.DefaultShellName, SchedulingConstants.Features.SelfService);

            var workingHours = new JsonArray([.. Enum.GetNames<DayOfWeek>().Select(name => new JsonObject { ["day"] = name, ["start"] = "09:00", ["end"] = "17:00" })]);

            await _site.Host.RunRecipeAsync(ShellSettings.DefaultShellName, new JsonObject
            {
                ["name"] = "BookingPageJourney",
                ["steps"] = new JsonArray(
                    new JsonObject
                    {
                        ["name"] = "Calendars",
                        ["Calendars"] = new JsonArray(new JsonObject
                        {
                            ["itemId"] = "journeydoctorcal",
                            ["name"] = "Dr. Smith",
                            ["type"] = SchedulingConstants.CalendarType,
                            ["timeZoneId"] = "America/Los_Angeles",
                        }),
                    },
                    new JsonObject
                    {
                        ["name"] = SchedulingConstants.RecipeStepName,
                        ["Resources"] = new JsonArray(new JsonObject
                        {
                            ["itemId"] = "journeydoctor",
                            ["name"] = "Dr. Smith",
                            ["kind"] = "Staff",
                            ["calendarId"] = "journeydoctorcal",
                            ["timeZoneId"] = "America/Los_Angeles",
                            ["availabilityMode"] = "WorkingHours",
                            ["workingHours"] = workingHours,
                            ["enabled"] = true,
                        }),
                        ["AppointmentTypes"] = new JsonArray(new JsonObject
                        {
                            ["itemId"] = "journeyconsultation",
                            ["name"] = "Consultation",
                            ["description"] = "A first visit with one of our doctors.",
                            ["slug"] = "journey-consultation",
                            ["durationMinutes"] = 30,
                            ["slotIntervalMinutes"] = 30,
                            ["capacity"] = 50,
                            ["resourceIds"] = new JsonArray("journeydoctor"),
                            ["allowSelfService"] = true,
                            ["enabled"] = true,
                        }),
                    }),
            });

            _isSetUp = true;
        }
        finally
        {
            _setUp.Release();
        }
    }
}
