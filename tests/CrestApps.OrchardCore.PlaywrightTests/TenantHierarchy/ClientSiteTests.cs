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

    public static TheoryData<string, string, string> Tasks
    {
        get
        {
            var data = new TheoryData<string, string, string>();

            foreach (var viewport in Viewport.All)
            {
                data.Add("CreateChildTenantTask", "Slug", viewport.Name);
                data.Add("SuspendChildTenantTask", "TenantName", viewport.Name);
                data.Add("ResumeChildTenantTask", "TenantName", viewport.Name);
            }

            return data;
        }
    }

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
    public async Task TheListOfSites_LinksToTheClient(string viewportName)
    {
        // Arrange
        await using var page = await _parent.OpenAsync(viewportName);
        var name = NewName("Fabrikam");
        var client = await _parent.AddClientAsync(name);
        var slug = NewSlug();
        await _parent.AddSiteAsync($"{name} site", slug, client);

        // Act
        await page.GotoAsync($"Admin/children?Options.Search={slug}");
        await CheckAsync(page, "tenant-hierarchy-list-owner");
        await page.Page.Locator($"a[href*='{client.Id}']", new() { HasTextString = name }).First.ClickAsync();

        // Assert
        await page.Page.WaitForURLAsync($"**/ContentItems/{client.Id}/Display");
        await Assertions.Expect(page.Page.Locator("[data-th-owner-children]")).ToContainTextAsync($"{name} site");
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
        await CheckAsync(page, "tenant-hierarchy-edit-owner");
        await picker.Locator(".dropdown-toggle").First.ClickAsync();
        await picker.Locator(".bs-searchbox input").FillAsync(name);
        await picker.Locator(".dropdown-menu li a", new() { HasTextString = name }).First.ClickAsync();
        await page.Page.Locator("#th-child-form button[type='submit']").ClickAsync();
        await page.Page.WaitForURLAsync(url => !url.Contains("/edit", StringComparison.OrdinalIgnoreCase));

        // Assert
        await page.GotoAsync($"Admin/Contents/ContentItems/{client.Id}/Display");
        await Assertions.Expect(page.Page.Locator("[data-th-owner-children]")).ToContainTextAsync($"{name} site");
        Assert.Empty(page.Problems);
    }

    [Theory]
    [MemberData(nameof(Tasks))]
    public async Task ATask_KeepsWhatIsTypedInTheWorkflowDesigner(string taskName, string field, string viewportName)
    {
        // Arrange
        await using var page = await _parent.OpenAsync(viewportName);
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
        await page.ScreenshotAsync($"tenant-hierarchy-{taskName}");

        // The page around the form is Orchard Core's, so only the form is measured.
        var overflow = await form.EvaluateAsync<int>("form => form.scrollWidth - form.clientWidth");
        await page.GotoAsync(designer, LoadState.Load);

        // Assert
        await Assertions.Expect(input).ToHaveValueAsync(value);
        await Assertions.Expect(owner).ToHaveValueAsync(new Regex("ReferenceId"));
        Assert.True(overflow <= 1, $"The fields are {overflow}px wider than the panel.");
        Assert.Empty(page.Problems);
    }

    private static async Task CheckAsync(SitePage page, string name)
    {
        var accessibility = await page.CheckAccessibilityAsync();
        var ux = await page.CheckUxAsync();
        await page.ScreenshotAsync(name);

        PageAssert.NoFindings(name, page, accessibility, ux);
    }

    private static string NewName(string prefix)
        => $"{prefix} {Guid.NewGuid().ToString("N")[..6]}";

    private static string NewSlug()
        => $"s{Guid.NewGuid().ToString("N")[..10]}";
}
