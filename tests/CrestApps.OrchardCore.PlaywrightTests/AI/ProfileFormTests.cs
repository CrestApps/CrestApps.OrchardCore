using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.PlaywrightTests.AI;

/// <summary>
/// The browser refuses to submit a form with an invalid field, and shows nothing when the field is on a tab that is not
/// open: the profile page opens the field's tab, so the person sees what to correct.
/// </summary>
public sealed class ProfileFormTests
{
    private readonly SiteFixture _site;

    public ProfileFormTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task Save_OpensTheTabOfAnInvalidField(string viewportName)
    {
        // Arrange: a value out of range on the first tab, then another tab.
        await using var page = await _site.OpenAsync(Viewport.Named(viewportName));

        await page.GotoAsync("Admin/ai/profile/create");

        var messages = page.Page.Locator("input[name$='PastMessagesCount']");

        await messages.FillAsync("50");
        await page.Page.GetByRole(AriaRole.Tab, new() { Name = "Capabilities", Exact = true }).First.ClickAsync();
        await Assertions.Expect(messages).ToBeHiddenAsync();

        // Act
        await page.Page.Locator(".action-bar-bottom button[type='submit']").First.ClickAsync();
        await Assertions.Expect(messages).ToBeFocusedAsync();

        // Assert: the field shows, and the sticky bar of buttons doesn't cover it.
        await Assertions.Expect(messages).ToBeInViewportAsync(new() { Ratio = 1 });
        Assert.True(await messages.EvaluateAsync<bool>("input => { const box = input.getBoundingClientRect(); return document.elementFromPoint(box.x + box.width / 2, box.y + box.height / 2) === input; }"));
        await page.ScreenshotAsync("ai-profile-invalid-field");
        PageAssert.NoFindings("ai-profile-invalid-field", page, await page.CheckAccessibilityAsync(), await page.CheckUxAsync());
    }
}
