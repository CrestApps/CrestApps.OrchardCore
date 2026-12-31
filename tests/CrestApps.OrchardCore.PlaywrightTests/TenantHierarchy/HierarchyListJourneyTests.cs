using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.PlaywrightTests.TenantHierarchy;

/// <summary>
/// The three admin lists of Tenant Hierarchy: the parents on the platform, the child tenants of one parent, and the rules
/// that say who may open the child tenants.
/// </summary>
public sealed class HierarchyListJourneyTests : IClassFixture<ParentSiteFixture>
{
    private const string ParentsPath = "Admin/tenant-hierarchy";
    private const string RulesPath = "Admin/children/access";
    private const string EditorRule = "Everyone with the Editor role";

    private readonly ParentSiteFixture _parent;

    public HierarchyListJourneyTests(ParentSiteFixture parent)
    {
        _parent = parent;
    }

    public static TheoryData<string> Viewports
        => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task ThePlatform_FindsAParentByItsChild_AndOpensItsChildTenants(string viewportName)
    {
        // Arrange
        await using var page = await _parent.OpenPlatformAsync(viewportName);
        var list = new AdminListPage(page);
        var name = $"Contoso {Guid.NewGuid().ToString("N")[..6]}";

        await _parent.AddSiteAsync(name, $"s{Guid.NewGuid().ToString("N")[..10]}");

        // Act and assert: the list names the parent with its child tenant.
        await page.GotoAsync(ParentsPath);
        await Assertions.Expect(list.Row("Agency")).ToContainTextAsync("Running");
        await Assertions.Expect(list.Row("Agency")).ToContainTextAsync(name);
        await list.CheckAsync("tenant-hierarchy-parents");

        // A search finds a parent by the name of a child tenant, and says when it finds none.
        await list.SearchAsync(name);
        await page.Page.Locator("#search-box").PressAsync("Enter");
        await page.Page.WaitForURLAsync("**search=Contoso**");
        await Assertions.Expect(list.Row("Agency")).ToBeVisibleAsync();
        await page.GotoAsync($"{ParentsPath}?search=nobody");
        await Assertions.Expect(page.Page.GetByText("No parent tenant matches your search.")).ToBeVisibleAsync();

        // Suspending a parent asks first; it stays on when the answer is no.
        await page.GotoAsync(ParentsPath);
        await list.AskAsync(list.Row("Agency"), "a[href*='/suspend' i]");
        await Assertions.Expect(list.Question).ToContainTextAsync("Suspend Agency and every running child tenant?");
        await list.AnswerAsync(confirm: false);
        await Assertions.Expect(list.Row("Agency")).ToContainTextAsync("Running");

        // Its own screen lists its child tenants.
        await list.Row("Agency").GetByRole(AriaRole.Link, new() { Name = "Manage" }).ClickAsync();
        await page.Page.WaitForURLAsync("**/tenant-hierarchy/parents/**");
        await Assertions.Expect(list.Row(name)).ToContainTextAsync("Running");
        await Assertions.Expect(list.Row(name).GetByRole(AriaRole.Link, new() { Name = "View" })).ToBeVisibleAsync();
        await list.CheckAsync("tenant-hierarchy-parent-children");
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task AParent_AddsAnAccessRule_AndRemovesIt(string viewportName)
    {
        // Arrange
        await using var page = await _parent.OpenAsync(viewportName);
        var list = new AdminListPage(page);

        // Act and assert: a new parent has one rule, which lets its administrators in.
        await page.GotoAsync(RulesPath);
        await Assertions.Expect(list.VisibleRows).ToHaveCountAsync(1);
        await Assertions.Expect(list.Row("Everyone with the Administrator role")).ToBeVisibleAsync();

        await page.Page.Locator("#PrincipalRole").SelectOptionAsync("Editor");
        await page.Page.Locator("#th-child-role-Author").CheckAsync();
        await page.Page.GetByRole(AriaRole.Button, new() { Name = "Add rule" }).ClickAsync();
        await Assertions.Expect(list.VisibleRows).ToHaveCountAsync(2);
        await Assertions.Expect(list.Row(EditorRule)).ToContainTextAsync("Author");
        await list.CheckAsync("tenant-hierarchy-access");

        // Removing the rule asks first, and keeps it when the answer is no.
        await list.AskAsync(list.Row(EditorRule), "a[href*='/remove' i]");
        await Assertions.Expect(list.Question).ToContainTextAsync("Remove this rule?");
        await list.AnswerAsync(confirm: false);
        await Assertions.Expect(list.Row(EditorRule)).ToBeVisibleAsync();
        await list.AskAsync(list.Row(EditorRule), "a[href*='/remove' i]");
        await list.AnswerAsync(confirm: true);
        await Assertions.Expect(list.Row(EditorRule)).ToHaveCountAsync(0);
        await Assertions.Expect(list.VisibleRows).ToHaveCountAsync(1);
        Assert.Empty(page.Problems);
    }
}
