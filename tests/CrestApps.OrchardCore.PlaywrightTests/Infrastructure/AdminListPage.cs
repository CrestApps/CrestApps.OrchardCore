using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.PlaywrightTests.Infrastructure;

/// <summary>
/// What the journeys of an admin list do on its page: find a row, search, and answer the question an action of a row asks.
/// </summary>
public sealed class AdminListPage
{
    private readonly SitePage _page;

    /// <summary>
    /// Initializes a new instance of the <see cref="AdminListPage"/> class.
    /// </summary>
    /// <param name="page">The page that shows the list.</param>
    public AdminListPage(SitePage page)
    {
        _page = page;
    }

    /// <summary>
    /// Gets the rows the list shows; a row the search left out is hidden.
    /// </summary>
    public ILocator VisibleRows => _page.Page.Locator("[data-filter-value]:visible");

    /// <summary>
    /// Gets the message under the list when a search finds nothing.
    /// </summary>
    public ILocator NoResults => _page.Page.Locator("#list-alert");

    /// <summary>
    /// Gets the open question of the admin's confirm dialog.
    /// </summary>
    public ILocator Question => _page.Page.Locator(".modal.show .modal-body");

    /// <summary>
    /// Returns the row that shows a text.
    /// </summary>
    /// <param name="text">The text, such as the record's name.</param>
    /// <returns>The row.</returns>
    public ILocator Row(string text)
        => _page.Page.Locator("[data-filter-value]").Filter(new() { HasText = text });

    /// <summary>
    /// Asserts that the page has the shared list script, Bootstrap and the admin's styles. Orchard Core renders a page
    /// that names a script no feature defines without any of them, and answers 200.
    /// </summary>
    /// <returns>A task.</returns>
    public async Task AssertHasItsScriptsAndStylesAsync()
    {
        await Assertions.Expect(_page.Page.Locator("script[src*='/list-management-ui.']")).ToHaveCountAsync(1);
        Assert.True(await _page.Page.EvaluateAsync<bool>("() => typeof window.listManagementUI === 'object' && typeof window.bootstrap === 'object'"));
        Assert.NotEmpty(await _page.Page.EvaluateAsync<string>("() => getComputedStyle(document.documentElement).getPropertyValue('--bs-body-color')"));
        await Assertions.Expect(NoResults).ToBeHiddenAsync();
    }

    /// <summary>
    /// Types in the list's search box.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>A task.</returns>
    public Task SearchAsync(string text)
        => _page.Page.Locator("#search-box").FillAsync(text);

    /// <summary>
    /// Presses an action of a row that asks first, in the row's menu when it is there, and waits for the question.
    /// </summary>
    /// <param name="row">The row.</param>
    /// <param name="actionSelector">The action's selector: a link to the delete address by default.</param>
    /// <returns>A task.</returns>
    public async Task AskAsync(ILocator row, string actionSelector = "a[href*='/delete/' i]")
    {
        var action = row.Locator(actionSelector);

        // The list's settings decide whether a row shows its actions as buttons or in a menu.
        if (!await action.IsVisibleAsync())
        {
            await row.Locator("[data-bs-toggle='dropdown']").ClickAsync();
        }

        await action.ClickAsync();
        await Assertions.Expect(Question).ToBeVisibleAsync();
    }

    /// <summary>
    /// Answers the question.
    /// </summary>
    /// <param name="confirm">Whether to go on with the action, or to cancel it.</param>
    /// <returns>A task.</returns>
    public async Task AnswerAsync(bool confirm)
    {
        var dialog = _page.Page.Locator(".modal.show");
        var answer = confirm ? dialog.Locator("#modalOkButton") : dialog.GetByRole(AriaRole.Button, new() { Name = "Cancel" });

        await answer.ClickAsync();
        await Assertions.Expect(_page.Page.Locator(".modal.show")).ToHaveCountAsync(0);
    }

    /// <summary>
    /// Saves a screenshot and asserts that the page has no problem and no accessibility or UX finding of its own.
    /// </summary>
    /// <param name="name">The screenshot's name.</param>
    /// <param name="upstreamFindings">The starts of findings in upstream markup this page is known to have.</param>
    /// <returns>A task.</returns>
    public async Task CheckAsync(string name, params string[] upstreamFindings)
    {
        await _page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await _page.ScreenshotAsync(name);
        PageAssert.NoFindings(name, _page, await _page.CheckAccessibilityAsync(), await _page.CheckUxAsync(), upstreamFindings);
    }
}
