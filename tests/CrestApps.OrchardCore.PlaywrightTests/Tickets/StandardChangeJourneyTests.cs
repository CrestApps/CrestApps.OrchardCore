using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Tickets.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.PlaywrightTests.Tickets;

/// <summary>
/// Standard changes with two people: one writes a routine change and can't make it a template, another who may approve
/// changes does, and only then the first schedules a change made from it. Editing the template's plan ends it. A change
/// its approvers approved is made a template with 'Make template'.
/// </summary>
public sealed class StandardChangeJourneyTests
{
    private const string WriterRole = "JourneyChangeManager";
    private const string ApproverRole = "JourneyChangeApprover";

    private readonly SiteFixture _site;

    public StandardChangeJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task ATemplate_NeedsASecondPerson_AndEndsWhenItsPlanChanges(string viewportName)
    {
        // Arrange
        var viewport = Viewport.Named(viewportName);
        var people = await PrepareAsync(viewport);
        var subject = $"Restart the print server {people.Suffix}";
        await using var writer = await OpenAsync(viewport, people.Writer);
        await using var approver = await OpenAsync(viewport, people.Approver);

        // Act 1: the writer opens a standard change. They can't make it a template, and the switch says who can.
        await writer.GotoAsync($"Admin/tickets/new/{TicketsCmdbConstants.Changes.ContentType}");
        await writer.Page.Locator("[name='TitlePart.Title']").FillAsync(subject);
        await writer.Page.Locator("textarea[name='Body']").FillAsync("The print server hangs once a month.");
        await Field(writer, "Type").SelectOptionAsync(nameof(ChangeType.Standard));
        await Field(writer, "ImplementationPlan").FillAsync("Restart the print spooler.\nCheck the queue.");
        await Assertions.Expect(TemplateSwitch(writer)).ToBeDisabledAsync();
        await CheckAsync(writer, "standard-change-new");
        await writer.Page.Locator(".action-bar-bottom button[type='submit']").ClickAsync();
        await writer.Page.WaitForURLAsync(url => url.Contains("/ticket/", StringComparison.OrdinalIgnoreCase));
        await writer.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        var templatePath = new Uri(writer.Page.Url).AbsolutePath.TrimStart('/');

        await Assertions.Expect(TemplateSwitch(writer)).ToBeDisabledAsync();
        await Assertions.Expect(writer.Page.Locator("#change-template-hint")).ToContainTextAsync("Someone who may approve changes and didn't write any of the plan");
        await CheckAsync(writer, "standard-change-draft-writer");

        // Act 2: the approver, who wrote none of it, makes it a template with the keyboard; its plan is read-only for them.
        await approver.GotoAsync(templatePath);
        await Assertions.Expect(TemplateSwitch(approver)).ToBeEnabledAsync();
        await CheckAsync(approver, "standard-change-draft-approver");
        await approver.Page.Locator(".change-risk-answer").Last.FocusAsync();
        await approver.Page.Keyboard.PressAsync("Tab");
        await Assertions.Expect(TemplateSwitch(approver)).ToBeFocusedAsync();
        await approver.Page.Keyboard.PressAsync("Space");
        await Assertions.Expect(TemplateSwitch(approver)).ToBeCheckedAsync();
        await ScreenshotInDarkModeAsync(approver, "standard-change-draft-approver-dark");
        await SaveAsync(approver);
        await Assertions.Expect(approver.Page.Locator("#change-panel h2")).ToHaveTextAsync("Standard change template");
        await Assertions.Expect(approver.Page.Locator(".change-template-approved")).ToBeVisibleAsync();
        await Assertions.Expect(Field(approver, "ImplementationPlan")).Not.ToBeEditableAsync();
        await CheckAsync(approver, "standard-change-template-approver");

        // Act 3: the writer makes a change from it, sets its window and submits it, which schedules it.
        await writer.GotoAsync("Admin/tickets/changes/templates");
        await CheckAsync(writer, "standard-change-templates");
        await writer.Page.Locator(".admin-list-layout-selector > :last-child").ClickAsync();
        await writer.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await Assertions.Expect(writer.Page.GetByRole(AriaRole.Link, new() { Name = subject }).First).ToBeVisibleAsync();
        await CheckAsync(writer, "standard-change-templates-grid");
        await writer.GotoAsync("Admin/tickets/changes/templates?Q=nothing-" + people.Suffix);
        await Assertions.Expect(writer.Page.GetByText("Open an approved change and choose 'Make template'")).ToBeVisibleAsync();
        await CheckAsync(writer, "standard-change-templates-empty");
        await writer.GotoAsync("Admin/tickets/changes/templates");
        await writer.Page.Locator(".admin-list-layout-selector > :first-child").ClickAsync();
        await writer.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await TemplateRow(writer, subject).GetByRole(AriaRole.Button, new() { Name = "Use template" }).ClickAsync();
        await writer.Page.WaitForURLAsync(url => url.Contains("/ticket/", StringComparison.OrdinalIgnoreCase));
        await writer.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await Field(writer, "PlannedStart").FillAsync("2031-03-04T22:00");
        await Field(writer, "PlannedEnd").FillAsync("2031-03-04T23:00");
        await SaveAsync(writer);
        await writer.Page.Locator(".change-move[data-state='Assessment']").ClickAsync();
        await Assertions.Expect(writer.Page.Locator(".change-state")).ToHaveAttributeAsync("data-state", nameof(ChangeState.Scheduled));
        await CheckAsync(writer, "standard-change-scheduled");

        // Act 4: the writer changes the template's plan, and it is no longer a template.
        await writer.GotoAsync(templatePath);
        await CheckAsync(writer, "standard-change-template-writer");
        await Field(writer, "ImplementationPlan").FillAsync("Replace the print server.");
        await SaveAsync(writer);
        await Assertions.Expect(writer.Page.Locator("body")).ToContainTextAsync("The plan changed, so this is no longer a standard change template.");
        await Assertions.Expect(writer.Page.Locator("#change-panel h2")).ToHaveTextAsync("Change");
        await Assertions.Expect(TemplateSwitch(writer)).ToBeDisabledAsync();
        await CheckAsync(writer, "standard-change-template-ended");
        await writer.GotoAsync("Admin/tickets/changes/templates");
        await Assertions.Expect(TemplateRow(writer, subject)).ToHaveCountAsync(0);
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task AnApprovedChange_IsMadeATemplate(string viewportName)
    {
        // Arrange
        var viewport = Viewport.Named(viewportName);
        var people = await PrepareAsync(viewport);
        var subject = $"Renew the certificate {people.Suffix}";
        await using var writer = await OpenAsync(viewport, people.Writer);
        await using var approver = await OpenAsync(viewport, people.Approver);

        await writer.GotoAsync($"Admin/tickets/new/{TicketsCmdbConstants.Changes.ContentType}");
        await writer.Page.Locator("[name='TitlePart.Title']").FillAsync(subject);
        await writer.Page.Locator("textarea[name='Body']").FillAsync("The certificate ends every year.");
        await Field(writer, "ImplementationPlan").FillAsync("Install the new certificate.");
        await Field(writer, "PlannedStart").FillAsync("2031-03-05T22:00");
        await Field(writer, "PlannedEnd").FillAsync("2031-03-05T23:00");
        await writer.Page.Locator(".action-bar-bottom button[type='submit']").ClickAsync();
        await writer.Page.WaitForURLAsync(url => url.Contains("/ticket/", StringComparison.OrdinalIgnoreCase));
        await writer.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        var changePath = new Uri(writer.Page.Url).AbsolutePath.TrimStart('/');

        // Act 1: submitted, it waits for its approver, and it can't be made a template yet.
        await writer.Page.Locator(".change-move[data-state='Assessment']").ClickAsync();
        await Assertions.Expect(writer.Page.Locator(".change-state")).ToHaveAttributeAsync("data-state", nameof(ChangeState.AwaitingApproval));
        await Assertions.Expect(writer.Page.Locator(".change-make-template")).ToHaveCountAsync(0);

        // Act 2: the approver approves it.
        await approver.GotoAsync(changePath);
        await approver.Page.Locator("#change-panel a.change-approval").ClickAsync();
        await approver.Page.WaitForURLAsync(url => url.Contains("/approvals/decide/", StringComparison.OrdinalIgnoreCase));
        await approver.Page.Locator("button[name='decision'][value='Approve']").ClickAsync();
        await approver.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        // Act 3: the writer makes a template of it.
        await writer.GotoAsync(changePath);
        await Assertions.Expect(writer.Page.Locator(".change-state")).ToHaveAttributeAsync("data-state", nameof(ChangeState.Approved));
        await CheckAsync(writer, "standard-change-approved-change");
        await ScreenshotInDarkModeAsync(writer, "standard-change-approved-change-dark");
        await writer.Page.Locator(".change-make-template").ClickAsync();
        await writer.Page.WaitForURLAsync(url => url.Contains("/ticket/", StringComparison.OrdinalIgnoreCase) && !url.EndsWith(changePath, StringComparison.OrdinalIgnoreCase));

        // Assert: a ticket of its own, listed as a template; the change itself is as it was.
        await Assertions.Expect(writer.Page.Locator("#change-panel h2")).ToHaveTextAsync("Standard change template");
        await Assertions.Expect(Field(writer, "ImplementationPlan")).ToHaveValueAsync("Install the new certificate.");
        await writer.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await CheckAsync(writer, "standard-change-made-from-approved");
        await writer.GotoAsync("Admin/tickets/changes/templates");
        await Assertions.Expect(TemplateRow(writer, subject)).ToHaveCountAsync(1);
        await writer.GotoAsync(changePath);
        await Assertions.Expect(writer.Page.Locator(".change-state")).ToHaveAttributeAsync("data-state", nameof(ChangeState.Approved));
    }

    private static ILocator Field(SitePage page, string name)
        => page.Page.Locator($"[name$='ChangePart.{name}']").First;

    private static ILocator TemplateSwitch(SitePage page)
        => page.Page.Locator("input[type='checkbox'][name$='ChangePart.IsTemplate']");

    // The templates list shows rows in both of Orchard Core's list layouts.
    private static ILocator TemplateRow(SitePage page, string subject)
        => page.Page.Locator("li, tr").Filter(new() { HasText = subject }).Filter(new() { Has = page.Page.Locator("form[action*='/change']") });

    private static async Task SaveAsync(SitePage page)
    {
        await page.Page.Locator(".action-bar-bottom button[type='submit']").First.ClickAsync();
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
    }

    private static async Task CheckAsync(SitePage page, string name)
    {
        await page.ScreenshotAsync(name);
        PageAssert.NoFindings(name, page, await page.CheckAccessibilityAsync(), await page.CheckUxAsync());
    }

    // The dark colors of the page as it is, to look at; the person's own choice of mode is left alone.
    private static async Task ScreenshotInDarkModeAsync(SitePage page, string name)
    {
        var mode = await page.Page.EvaluateAsync<string>("() => { const mode = document.documentElement.getAttribute('data-bs-theme'); document.documentElement.setAttribute('data-bs-theme', 'dark'); return mode; }");

        await page.ScreenshotAsync(name);
        await page.Page.EvaluateAsync("mode => mode === null ? document.documentElement.removeAttribute('data-bs-theme') : document.documentElement.setAttribute('data-bs-theme', mode)", mode);
    }

    private async Task<SitePage> OpenAsync(Viewport viewport, string userName)
    {
        var page = await _site.OpenAsync(viewport, signedIn: false);

        await page.SignInAsync(userName, TestSiteLogin.Password);

        return page;
    }

    // The feature, a role each for who manages and who approves changes, a policy approved by who may approve changes, and
    // two people of their own for the test.
    private async Task<(string Suffix, string Writer, string Approver)> PrepareAsync(Viewport viewport)
    {
        if (_site.SkipReason is not null)
        {
            Assert.Skip(_site.SkipReason);
        }

        if (_site.Host is null)
        {
            Assert.Skip("The journey needs two people with roles of their own on the hosted site.");
        }

        await _site.Host.EnableFeaturesAsync(ShellSettings.DefaultShellName, TicketsCmdbConstants.Features.Changes);

        var suffix = viewport.Name + Guid.NewGuid().ToString("n")[..4];
        var writer = "writer." + suffix;
        var approver = "approver." + suffix;

        await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, services => OrchardTestHost.RunRecipeAsync(services, new JsonObject
        {
            ["name"] = "StandardChangeRoles",
            ["steps"] = new JsonArray(new JsonObject
            {
                ["name"] = "Roles",
                ["Roles"] = new JsonArray(
                    Role(WriterRole, "Writes and manages changes.", TicketsChangesPermissions.ManageChanges.Name),
                    Role(ApproverRole, "Approves changes.", TicketsChangesPermissions.ApproveChanges.Name)),
            }),
        }));
        await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            await OrchardTestHost.CreateUserAsync(services, writer, WriterRole);
            await OrchardTestHost.CreateUserAsync(services, approver, ApproverRole);

            var policies = services.GetRequiredService<INamedCatalogManager<ApprovalPolicy>>();

            if (await policies.FindByNameAsync("JourneyChanges") is null)
            {
                var policy = await policies.NewAsync();

                policy.Name = "JourneyChanges";
                policy.Title = "Changes";
                policy.Type = TicketsCmdbConstants.Changes.ApprovalType;
                policy.Stages = [new ApprovalStage { Title = "CAB", Approvers = [new ApproverRule { Kind = ApproverRuleKinds.Permission, Value = TicketsChangesPermissions.ApproveChanges.Name }] }];
                await policies.CreateAsync(policy);
            }
        });

        return (suffix, writer, approver);

        static JsonObject Role(string name, string description, string permission)
            => new()
            {
                ["Name"] = name,
                ["Description"] = description,
                ["PermissionBehavior"] = "Add",
                ["Permissions"] = new JsonArray("AccessAdminPanel", TicketsPermissions.ViewAllTickets.Name, TicketsPermissions.EditTickets.Name, permission),
            };
    }
}
