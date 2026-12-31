using System.Globalization;
using CrestApps.OrchardCore.PlaywrightTests.Checkout;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.PlaywrightTests.Bookings;

/// <summary>
/// A customer who asked for too much in an hour keeps the page they were on, with what they typed and when to try again,
/// in place of a JSON text (#1801): the request to book, and a full date's waitlist, with and without its script.
/// </summary>
public sealed class RefusedBookingJourneyTests
{
    private readonly SiteFixture _site;

    public RefusedBookingJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task ARequestToBookOverTheLimit_KeepsTheFormAndItsMessage(string viewportName)
    {
        // Arrange: the customer has started the one checkout they may, and has a room in their cart.
        var store = await CheckoutLimitStore.GetAsync(_site);
        var (customer, _) = await store.OpenAsCustomerAsync(Viewport.Named(viewportName));
        await using var closing = customer;
        await RefusedPage.StartTheOnlyCheckoutAsync(customer);

        await customer.GotoAsync(CheckoutLimitStore.RoomPath);
        await customer.Page.Locator("[id$='-booking-date']").FillAsync(GetDay(30));
        await customer.Page.Locator("[id$='-booking-end']").FillAsync(GetDay(33));
        await RefusedPage.PostAsync(customer, customer.Page.Locator("form.product-add-to-cart button[type=submit]").First);
        await customer.GotoAsync("cart");
        await customer.Page.GetByRole(AriaRole.Link, new() { Name = "Request to book" }).ClickAsync();
        await customer.Page.GetByLabel("Your message").FillAsync("Two adults and a baby. A cot, please.");

        // Act
        var answer = await RefusedPage.PostAsync(customer, RefusedPage.Button(customer, "Send the request"));

        // Assert: the message is still there to send later, and so is the cart.
        await RefusedPage.CheckAsync(customer, answer, "Your request isn't sent", "booking-request-refused");
        await Assertions.Expect(customer.Page.GetByLabel("Your message")).ToHaveValueAsync("Two adults and a baby. A cot, please.");
        await customer.GotoAsync("cart");
        await Assertions.Expect(customer.Page.Locator(".product-cart-line")).ToHaveCountAsync(1);
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task AWaitlistOverTheLimit_SaysWhenToTryAgain_WithAndWithoutItsScript(string viewportName)
    {
        // Arrange: the customer is on one waitlist, which is as many as they may join.
        var store = await CheckoutLimitStore.GetAsync(_site);
        var (customer, _) = await store.OpenAsCustomerAsync(Viewport.Named(viewportName));
        await using var closing = customer;
        var form = customer.Page.Locator("form.booking-waitlist");
        var answerUnderTheForm = form.Locator("[data-booking-waitlist-message]");

        await customer.GotoAsync(CheckoutLimitStore.TourPath);
        await RefusedPage.PostAsync(customer, RefusedPage.Button(customer, "Join the waitlist"));
        await Assertions.Expect(answerUnderTheForm).ToContainTextAsync("You're on the waitlist.");

        // Act 1: the page's script sends the form and shows the answer under it.
        var answer = await RefusedPage.PostAsync(customer, RefusedPage.Button(customer, "Join the waitlist"));

        // Assert 1: the script still gets the JSON every script gets.
        Assert.Equal(429, answer.Status);
        Assert.Equal("application/problem+json", await answer.HeaderValueAsync("content-type"));
        await Assertions.Expect(answerUnderTheForm).ToContainTextAsync("You weren't added to the waitlist");
        await Assertions.Expect(answerUnderTheForm).ToContainTextAsync("minutes.");
        customer.ClearProblems();
        await RefusedPage.CheckInBothColorsAsync(customer, "waitlist-refused");

        // Act 2: without scripts the browser itself posts the form, which is what submit() does.
        answer = await customer.Page.RunAndWaitForResponseAsync(
            () => form.EvaluateAsync("form => form.submit()"),
            response => response.Request.Method == "POST");
        await customer.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        // Assert 2: a page that leads back to the tour.
        await RefusedPage.CheckAsync(customer, answer, "You weren't added to the waitlist", "waitlist-refused-without-script");
        await customer.Page.GetByRole(AriaRole.Link, new() { Name = "Go back" }).ClickAsync();
        await Assertions.Expect(customer.Page.GetByRole(AriaRole.Heading, new() { Name = "Alpine Lakes Tour" })).ToBeVisibleAsync();

        // Act 3: the header's market picker returns the shopper to the address they are on, which is the waitlist's own.
        answer = await customer.GotoAsync("bookings/waitlist");

        // Assert 3: the store, not an error page.
        Assert.Equal(200, answer.Status);
        Assert.Equal(store.BaseAddress.ToString().TrimEnd('/'), customer.Page.Url.TrimEnd('/'));
    }

    private static string GetDay(int daysFromNow)
        => DateTime.UtcNow.AddDays(daysFromNow).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
