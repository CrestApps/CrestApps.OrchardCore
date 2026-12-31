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
    private const string Consultation = "journey-consultation";

    // Has one time a day, for one person.
    private const string LastTime = "journey-last-time";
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
        await Expect(BookButton(customer)).ToHaveCountAsync(1);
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

        // Act 3: the customer fills in the form for a day's last time, and somebody else books it before they send it.
        var lastDay = await GetDayAsync(viewport.IsMobile ? 5 : 4);
        await FillAsync(customer, LastTime, lastDay, time: 0, email);
        await BookAsync(visitor, lastDay, time: 0, "last-" + email, LastTime);
        await Expect(visitor.Page).ToHaveURLAsync(new Regex("/book/manage/"));
        refused = await SendAsync(customer);

        // Assert 3: no time is left to show, and what they typed is still there. There is nothing to send, so no button and no
        // Enter sends it.
        Assert.Equal(429, refused.Status);
        await Expect(customer.Page.Locator(".alert-danger")).ToContainTextAsync("Your time isn't booked");
        await Expect(customer.Page.Locator("label[for^='slot-']")).ToHaveCountAsync(0);
        await Expect(customer.Page.Locator("#CustomerName")).ToHaveValueAsync("Ana Reyes");
        await Expect(customer.Page.Locator("#CustomerEmail")).ToHaveValueAsync(email);
        await Expect(customer.Page.Locator("#Notes")).ToHaveValueAsync("My left knee.");
        await Expect(BookButton(customer)).ToHaveCountAsync(0);
        await customer.Page.EvaluateAsync("""
            () => document.addEventListener('submit', event => {
              event.preventDefault();
              document.body.dataset.sent = 'yes';
            })
            """);
        await customer.Page.Locator("#CustomerName").PressAsync("Enter");
        Assert.Null(await customer.Page.Locator("body").GetAttributeAsync("data-sent"));
        customer.ClearProblems();
        await CheckAsync(customer, "booking-limit-reached-no-time-left");
    }

    private static ILocatorAssertions Expect(ILocator locator)
        => Assertions.Expect(locator);

    private static IPageAssertions Expect(IPage page)
        => Assertions.Expect(page);

    private static ILocator BookButton(SitePage page)
        => page.Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Book", Exact = true });

    private static async Task OpenAsync(SitePage page, string day, string type = Consultation)
    {
        var response = await page.GotoAsync($"book/{type}?date={day}");

        Assert.True(response?.Ok, $"The booking page answered {response?.Status}.");
    }

    // Books an open time of the day through the form, a different one each time since a customer books a time only once, and
    // returns the answer to the post.
    private static async Task<IResponse> BookAsync(SitePage page, string day, int time, string email, string type = Consultation)
    {
        await FillAsync(page, type, day, time, email);

        return await SendAsync(page);
    }

    private static async Task FillAsync(SitePage page, string type, string day, int time, string email)
    {
        await OpenAsync(page, day, type);
        await page.Page.Locator("label[for^='slot-']").Nth(time).ClickAsync();
        await page.Page.GetByLabel("Name").FillAsync("Ana Reyes");
        await page.Page.GetByLabel("Email").FillAsync(email);
        await page.Page.GetByLabel("Notes").FillAsync("My left knee.");
    }

    private static async Task<IResponse> SendAsync(SitePage page)
    {
        var answer = await page.Page.RunAndWaitForResponseAsync(
            () => BookButton(page).ClickAsync(),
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

    // A day soon, on which the doctors work whatever day of the week it is.
    private Task<string> GetDayAsync(int daysFromNow = 3)
        => _site.Host.InTenantAsync(ShellSettings.DefaultShellName, services =>
            Task.FromResult(services.GetRequiredService<global::OrchardCore.Modules.IClock>().UtcNow.AddDays(daysFromNow).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));

    // A consultation with room for every booking of the run, and a short visit with one time a day, seeded once.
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

            await _site.Host.RunRecipeAsync(ShellSettings.DefaultShellName, new JsonObject
            {
                ["name"] = "BookingPageJourney",
                ["steps"] = new JsonArray(
                    new JsonObject
                    {
                        ["name"] = "Calendars",
                        ["Calendars"] = new JsonArray(Calendar("journeydoctor", "Dr. Smith"), Calendar("journeylocum", "Dr. Jones")),
                    },
                    new JsonObject
                    {
                        ["name"] = SchedulingConstants.RecipeStepName,
                        ["Resources"] = new JsonArray(Doctor("journeydoctor", "Dr. Smith", "17:00"), Doctor("journeylocum", "Dr. Jones", "09:30")),
                        ["AppointmentTypes"] = new JsonArray(
                            AppointmentType(Consultation, "Consultation", "journeydoctor", capacity: 50),
                            AppointmentType(LastTime, "Short visit", "journeylocum", capacity: 1)),
                    }),
            });

            _isSetUp = true;
        }
        finally
        {
            _setUp.Release();
        }
    }

    private static JsonObject Calendar(string doctorId, string name)
        => new()
        {
            ["itemId"] = doctorId + "cal",
            ["name"] = name,
            ["type"] = SchedulingConstants.CalendarType,
            ["timeZoneId"] = "America/Los_Angeles",
        };

    private static JsonObject Doctor(string id, string name, string end)
        => new()
        {
            ["itemId"] = id,
            ["name"] = name,
            ["kind"] = "Staff",
            ["calendarId"] = id + "cal",
            ["timeZoneId"] = "America/Los_Angeles",
            ["availabilityMode"] = "WorkingHours",
            ["workingHours"] = new JsonArray([.. Enum.GetNames<DayOfWeek>().Select(day => new JsonObject { ["day"] = day, ["start"] = "09:00", ["end"] = end })]),
            ["enabled"] = true,
        };

    private static JsonObject AppointmentType(string slug, string name, string doctorId, int capacity)
        => new()
        {
            ["itemId"] = slug,
            ["name"] = name,
            ["description"] = "A visit with one of our doctors.",
            ["slug"] = slug,
            ["durationMinutes"] = 30,
            ["slotIntervalMinutes"] = 30,
            ["capacity"] = capacity,
            ["resourceIds"] = new JsonArray(doctorId),
            ["allowSelfService"] = true,
            ["enabled"] = true,
        };
}
