using System.Text.RegularExpressions;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Playwright;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.PlaywrightTests.TenantHierarchy;

/// <summary>
/// An agency that runs a site for each of its clients: the client's page shows the site, the site shows the client, an
/// overdue invoice suspends it and a payment brings it back. Also edits the three workflow tasks that do it.
/// </summary>
public sealed class ClientSiteTests : IClassFixture<ParentSiteFixture>
{
    private readonly ParentSiteFixture _parent;

    public ClientSiteTests(ParentSiteFixture parent)
    {
        _parent = parent;
    }

    public static TheoryData<string> Viewports
        => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task AnOverdueClient_LosesTheSite_UntilTheInvoiceIsPaid(string viewportName)
    {
        // Arrange
        await using var page = await _parent.OpenAsync(viewportName);
        var name = NewName("Contoso");
        var client = await _parent.AddClientAsync(name);
        var site = await _parent.AddSiteAsync($"{name} site", NewSlug(), client);
        var clientPage = $"Admin/Contents/ContentItems/{client.Id}/Display";
        var card = page.Page.Locator("[data-th-owner-children]");

        // Act and assert: the page of the client shows a running site.
        await page.GotoAsync(clientPage);
        await Assertions.Expect(card).ToContainTextAsync($"{name} site");
        await Assertions.Expect(card).ToContainTextAsync("Running");
        await CheckAsync(page, "tenant-hierarchy-client-running");

        await _parent.RaiseAsync("TransactionOverdueEvent", client);
        await page.GotoAsync(clientPage);
        await Assertions.Expect(card).ToContainTextAsync("Suspended");
        await CheckAsync(page, "tenant-hierarchy-client-suspended");
        Assert.False(_parent.Host.GetSettings(site.TenantName).IsRunning());

        // The invoice can be found overdue again before it is paid.
        await _parent.RaiseAsync("TransactionOverdueEvent", client);
        await _parent.RaiseAsync("TransactionSettledEvent", client);
        await page.GotoAsync(clientPage);
        await Assertions.Expect(card).ToContainTextAsync("Running");
        Assert.True(_parent.Host.GetSettings(site.TenantName).IsRunning());
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task ASiteAPersonKeepsSuspended_StaysSuspendedAfterAPayment(string viewportName)
    {
        // Arrange
        await using var page = await _parent.OpenAsync(viewportName);
        var name = NewName("Adventure");
        var client = await _parent.AddClientAsync(name);
        var slug = NewSlug();
        var site = await _parent.AddSiteAsync($"{name} site", slug, client);
        await _parent.RaiseAsync("TransactionOverdueEvent", client);

        // Act: the page of the action, then the list that says who keeps it suspended and why.
        await page.GotoAsync($"Admin/children/{site.EntryId}/suspend");
        await page.Page.Locator("#Reason").FillAsync("Under investigation");
        await CheckAsync(page, "tenant-hierarchy-keep-suspended");
        await page.Page.Locator(".action-bar-bottom button[type='submit']").ClickAsync();
        await page.Page.WaitForURLAsync(url => !url.Contains("/suspend", StringComparison.OrdinalIgnoreCase));
        await _parent.RaiseAsync("TransactionSettledEvent", client);
        await page.GotoAsync($"Admin/children?Options.Search={slug}");

        // Assert
        await Assertions.Expect(page.Page.Locator($"[data-entry-id='{site.EntryId}']")).ToContainTextAsync("Under investigation");
        await CheckAsync(page, "tenant-hierarchy-list-kept-suspended", "focus-visible: button \"State\"", "focus-visible: button \"Sort\"");
        Assert.False(_parent.Host.GetSettings(site.TenantName).IsRunning());
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task TheListOfSites_LinksToTheClient(string viewportName)
    {
        // Arrange
        await using var page = await _parent.OpenAsync(viewportName);
        var name = NewName("Fabrikam");
        var client = await _parent.AddClientAsync(name);

        // Long, as the checks below find a page that scrolls sideways on a phone.
        var slug = $"{NewSlug()}-with-a-very-long-address";
        await _parent.AddSiteAsync($"{name} site", slug, client);

        // Act
        await page.GotoAsync($"Admin/children?Options.Search={slug}");
        await CheckAsync(page, "tenant-hierarchy-list-owner", "focus-visible: button \"State\"", "focus-visible: button \"Sort\"");
        await page.Page.Locator($"a[href*='{client.Id}']", new() { HasTextString = name }).First.ClickAsync();

        // Assert
        await page.Page.WaitForURLAsync($"**/ContentItems/{client.Id}/Display");
        await Assertions.Expect(page.Page.Locator("[data-th-owner-children]")).ToContainTextAsync($"{name} site");
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task AFeatureOfASite_PressedTwice_IsChangedOnce(string viewportName)
    {
        // Arrange
        await using var page = await _parent.OpenAsync(viewportName);
        var site = await _parent.AddSiteAsync($"{NewName("Wingtip")} site", NewSlug());
        var features = $"Admin/children/{site.EntryId}/features";
        var row = page.Page.Locator("li, tr").Filter(new() { HasText = "OrchardCore.Markdown" }).Last;
        var change = row.Locator("[data-th-busy]");

        await page.GotoAsync(features);
        await CheckAsync(page, "tenant-hierarchy-features");

        // A change restarts the site, so an impatient second press is likely: at once, or once a slow restart takes longer than
        // the five seconds for which the admin theme's no-multisubmit drops one.
        foreach (var farApart in new[] { false, true })
        {
            var enabled = await row.GetByRole(AriaRole.Button, new() { Name = "Disable" }).CountAsync() > 0;

            // The page is gone once the site answers, so it keeps what the button said meanwhile.
            await change.EvaluateAsync("button => new MutationObserver(() => sessionStorage.setItem('journey-busy', button.textContent)).observe(button, { childList: true })");

            // Act
            var posts = await Presses.TwiceAsync(page, change, farApart);

            // Assert
            Assert.EndsWith(features, Assert.Single(posts), StringComparison.OrdinalIgnoreCase);
            await Assertions.Expect(page.Page.GetByText(enabled ? "The features were disabled." : "The features were enabled.")).ToBeVisibleAsync();
            await Assertions.Expect(change).ToHaveTextAsync(enabled ? "Enable" : "Disable");
            Assert.Equal(enabled ? "Disabling…" : "Enabling…", await page.Page.EvaluateAsync<string>("() => sessionStorage.getItem('journey-busy')"));
        }

        Assert.Empty(page.Problems);
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task TheEditPage_LinksASiteToAClient(string viewportName)
    {
        // Arrange
        await using var page = await _parent.OpenAsync(viewportName);
        var name = NewName("Northwind");
        var client = await _parent.AddClientAsync(name);
        var site = await _parent.AddSiteAsync($"{name} site", NewSlug());
        var picker = page.Page.Locator($"[data-th-owner-picker='{client.Kind}']");

        // Act
        await page.GotoAsync($"Admin/children/{site.EntryId}/edit");
        await Assertions.Expect(picker).ToBeHiddenAsync();
        await page.Page.Locator("[data-th-owner-kind]").SelectOptionAsync(client.Kind);
        await Assertions.Expect(picker).ToBeVisibleAsync();
        await CheckAsync(page, "tenant-hierarchy-edit-owner", "focus-visible: button \"Choose: Content item\"");

        // The picker lists its first records when it opens, and searches a moment after the text changes. Saving before both
        // have ended would cancel one, which is recorded as a failed request.
        var search = await picker.Locator("select[data-item-selector]").EvaluateAsync<string>("select => new URL(JSON.parse(select.dataset.itemSelectorConfig).endpoint, location.origin).pathname");
        await page.Page.RunAndWaitForRequestFinishedAsync(
            () => picker.Locator(".dropdown-toggle").First.ClickAsync(),
            new() { Predicate = request => request.Url.Contains(search, StringComparison.Ordinal) });
        await page.Page.RunAndWaitForRequestFinishedAsync(
            () => picker.Locator(".bs-searchbox input").FillAsync(name),
            new() { Predicate = request => request.Url.Contains(search, StringComparison.Ordinal) && request.Url.Contains("query=", StringComparison.Ordinal) });
        await picker.Locator(".dropdown-menu li a", new() { HasTextString = name }).First.ClickAsync();
        await page.Page.Locator("#th-child-form button[type='submit']").ClickAsync();
        await page.Page.WaitForURLAsync(url => !url.Contains("/edit", StringComparison.OrdinalIgnoreCase));

        // Assert
        await page.GotoAsync($"Admin/Contents/ContentItems/{client.Id}/Display");
        await Assertions.Expect(page.Page.Locator("[data-th-owner-children]")).ToContainTextAsync($"{name} site");
        Assert.True(page.Problems.Count == 0, string.Join(Environment.NewLine, page.Problems));
    }

    // At desktop size only: Orchard Core's workflow designer has no layout for a phone, so its canvas covers the fields there.
    [Theory]
    [InlineData("CreateChildTenantTask", "Slug")]
    [InlineData("SuspendChildTenantTask", "TenantName")]
    [InlineData("SuspendChildTenantTask", "Reason")]
    [InlineData("ResumeChildTenantTask", "TenantName")]
    public async Task ATask_KeepsWhatIsTypedInTheWorkflowDesigner(string taskName, string field)
    {
        // Arrange
        await using var page = await _parent.OpenAsync(Viewport.Desktop.Name);
        var (workflowTypeId, activityId) = await _parent.AddDraftAsync(taskName);
        var designer = $"Admin/Workflows/Types/Edit/{workflowTypeId}?activityId={activityId}";
        var form = page.Page.Locator($".workflow-designer-form[data-activity-id='{activityId}']");
        var input = form.Locator($"[name='{taskName}.{field}']");
        var owner = form.Locator($"[name='{taskName}.Owner']");
        const string value = "{{ Workflow.Input.Slug }}";

        // Act: the designer saves a field when it is left.
        await page.GotoAsync(designer, LoadState.Load);
        await Assertions.Expect(input).ToBeVisibleAsync();
        await input.FillAsync(value);
        await page.Page.RunAndWaitForResponseAsync(() => input.PressAsync("Tab"), response => response.Request.Method == "POST");
        await owner.FillAsync("Content:{{ Workflow.Input.ReferenceId }}");
        await page.Page.RunAndWaitForResponseAsync(() => owner.PressAsync("Tab"), response => response.Request.Method == "POST");
        await Assertions.Expect(page.Page.Locator("[data-cy=save-status]")).ToHaveAttributeAsync("data-status", "saved");
        await page.ScreenshotAsync($"tenant-hierarchy-{taskName}-{field}");

        // The page around the form is Orchard Core's, so only the form is measured.
        var overflow = await form.EvaluateAsync<int>("form => form.scrollWidth - form.clientWidth");
        await page.GotoAsync(designer, LoadState.Load);

        // Assert
        await Assertions.Expect(input).ToHaveValueAsync(value);
        await Assertions.Expect(owner).ToHaveValueAsync(new Regex("ReferenceId"));
        Assert.True(overflow <= 1, $"The fields are {overflow}px wider than the panel.");
        Assert.True(page.Problems.Count == 0, string.Join(Environment.NewLine, page.Problems));
    }

    // The select pickers are the admin theme's, which shows no focus on their buttons.
    private static async Task CheckAsync(SitePage page, string name, params string[] upstreamFindings)
    {
        var accessibility = await page.CheckAccessibilityAsync();
        var ux = await page.CheckUxAsync();
        await page.ScreenshotAsync(name);

        PageAssert.NoFindings(name, page, accessibility, ux, upstreamFindings);
    }

    private static string NewName(string prefix)
        => $"{prefix} {Guid.NewGuid().ToString("N")[..6]}";

    private static string NewSlug()
        => $"s{Guid.NewGuid().ToString("N")[..10]}";
}
