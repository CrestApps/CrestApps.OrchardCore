using CrestApps.Core;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Assets.Core.Services;
using CrestApps.OrchardCore.Assets.Models;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.ProfessionalServices.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Teams.Services;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Tickets.Changes.Approvals;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.ContentManagement;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.ProfessionalServices.PlaywrightTests;

/// <summary>
/// A normal change on a configuration item, approved by its CAB. The site gets, through its host, a firewall
/// asset, a CAB team the administrator is a member of (as a staff member), a Change approval policy whose stage is the
/// team, and a draft change with a planned window. In the browser the administrator links the firewall to the change from
/// the ticket's Assets panel, submits the change, approves it as the CAB on the approval page, schedules it, finds the
/// change on the firewall's page, and makes a standard change template of it.
/// </summary>
/// <remarks>
/// The administrator both asks and approves, so the policy lets the requester approve, as a one-person CAB would. The
/// test sets the site up through its host, so it is skipped against a running site named by
/// <see cref="ProfessionalServicesSiteFixture.SiteUrlVariable"/>.
/// </remarks>
public sealed class ChangeWithCabTests
{
    private static readonly TimeSpan _wait = TimeSpan.FromSeconds(60);

    private readonly ProfessionalServicesSiteFixture _site;

    public ChangeWithCabTests(ProfessionalServicesSiteFixture site)
    {
        _site = site;
    }

    [Fact]
    public async Task NormalChange_OnCi_ApprovedByCab()
    {
        _site.SkipWhenUnavailable();

        if (_site.Host is null)
        {
            Assert.Skip("The change test sets the site up through its host, so it runs on the hosted site only.");
        }

        // Arrange
        var suffix = Guid.NewGuid().ToString("n")[..6];
        var (ticketId, assetId) = await SetUpAsync(suffix);
        await using var context = await _site.Browser.NewContextAsync(new BrowserNewContextOptions { BaseURL = _site.SiteUrl.ToString() });
        var page = await context.NewPageAsync();
        page.SetDefaultTimeout((float)_wait.TotalMilliseconds);
        await SignInAsync(page);

        // Act: link the configuration item from the ticket's Assets panel.
        var ticketPage = await page.GotoAsync($"Admin/ticket/{ticketId}");
        Assert.True(ticketPage?.Ok, $"The change's page answered {ticketPage?.Status}: {await page.Locator("body").InnerTextAsync()}");
        // The asset picker searches the server: open it and search as a person does, then pick the asset it found.
        var picker = page.Locator(".bootstrap-select:has(#ticket-asset-choice)");
        await picker.Locator("button.dropdown-toggle").ClickAsync();
        await picker.Locator(".bs-searchbox input").FillAsync("Edge firewall " + suffix);
        await page.Locator($"#ticket-asset-choice option[value='{assetId}']").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Attached });
        await page.Locator("#ticket-asset-choice").SelectOptionAsync(assetId);
        await page.Keyboard.PressAsync("Escape");
        await page.Locator("#ticket-assets button[type='submit']:has-text('Add')").ClickAsync();
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        var assetsPanel = await page.Locator("#ticket-assets").InnerTextAsync();

        // Submit: a normal change waits for its CAB.
        await page.Locator(".change-move[data-state='Assessment']").ClickAsync();
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        var afterSubmit = await page.Locator("#change-panel").InnerTextAsync();

        // The CAB approves on the approval page.
        await page.Locator("#change-panel a.change-approval").ClickAsync();
        await page.WaitForURLAsync(url => url.Contains("/approvals/decide/", StringComparison.OrdinalIgnoreCase));
        await page.Locator("textarea[name$='Note']").First.FillAsync("Approved by the CAB.");
        await page.Locator("button[name='decision'][value='Approve']").ClickAsync();
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        // Back on the change, it is approved and can be scheduled in its window.
        await page.GotoAsync($"Admin/ticket/{ticketId}");
        var afterApproval = await page.Locator("#change-panel").InnerTextAsync();
        await page.Locator(".change-move[data-state='Scheduled']").ClickAsync();
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        var afterSchedule = await page.Locator("#change-panel").InnerTextAsync();

        // The firewall's page lists the change.
        await page.GotoAsync($"Admin/assets/view/{assetId}");
        var assetTickets = await page.Locator("#asset-tickets").InnerTextAsync();

        // The approved plan becomes a standard change template.
        await page.GotoAsync($"Admin/ticket/{ticketId}");
        await page.Locator(".change-make-template").ClickAsync();
        await page.WaitForURLAsync(url => url.Contains("/ticket/", StringComparison.OrdinalIgnoreCase) && !url.Contains(ticketId, StringComparison.OrdinalIgnoreCase));
        var templatePanel = await page.Locator("#change-panel").InnerTextAsync();

        // Assert
        Assert.Contains("Edge firewall " + suffix, assetsPanel, StringComparison.Ordinal);
        Assert.Contains("Awaiting approval", afterSubmit, StringComparison.Ordinal);
        Assert.Contains("Approved", afterApproval, StringComparison.Ordinal);
        Assert.Contains("Scheduled", afterSchedule, StringComparison.Ordinal);
        Assert.Contains("Upgrade the edge firewall " + suffix, assetTickets, StringComparison.Ordinal);
        Assert.Contains("Standard change template", templatePanel, StringComparison.Ordinal);
    }

    private async Task<(string TicketId, string AssetId)> SetUpAsync(string suffix)
        => await _site.Host.InTenantAsync(_site.Tenant, async services =>
        {
            // The configuration item.
            var types = services.GetRequiredService<AssetTypeManager>();
            var type = await types.NewAsync();

            type.Name = "Firewall " + suffix;
            type.Category = AssetCategory.Equipment;
            await types.CreateAsync(type);

            var assets = services.GetRequiredService<AssetManager>();
            var asset = await assets.NewAsync();

            asset.Name = "Edge firewall " + suffix;
            asset.AssetTypeId = type.ItemId;
            asset.LifecycleState = AssetLifecycleState.Deployed;
            await assets.CreateAsync(asset);

            // The CAB: a team the administrator is a member of, as a staff member.
            var users = services.GetRequiredService<UserManager<IUser>>();
            var admin = await users.FindByNameAsync(_site.UserName);
            var adminId = await users.GetUserIdAsync(admin);
            var teams = services.GetRequiredService<ITeamManager>();
            var team = await teams.NewAsync();

            team.Name = "CAB " + suffix;
            await teams.CreateAsync(team);

            var staff = services.GetRequiredService<IStaffMemberManager>();
            var member = await staff.NewAsync();

            member.DisplayName = "CAB member " + suffix;
            member.UserId = adminId;
            member.TeamMemberships = [new TeamMembership { TeamId = team.ItemId }];
            await staff.CreateAsync(member);

            // The CAB's policy for normal changes.
            var policies = services.GetRequiredService<INamedCatalogManager<ApprovalPolicy>>();
            var policy = await policies.NewAsync();

            policy.Name = "ChangeCab" + suffix;
            policy.Title = "Change advisory board " + suffix;
            policy.Type = TicketsCmdbConstants.Changes.ApprovalType;
            policy.AllowRequesterToApprove = true;
            policy.Stages = [new ApprovalStage { Title = "CAB", Approvers = [new ApproverRule { Kind = ApproverRuleKinds.Team, Value = team.ItemId }] }];
            policy.Put(new ChangePolicyConditions { ChangeTypes = [ChangeType.Normal] });
            await policies.CreateAsync(policy);

            // The draft change, planned tomorrow.
            var desk = (await services.GetRequiredService<ICatalog<TicketDesk>>().GetAllAsync()).OrderBy(item => item.Name, StringComparer.Ordinal).First();
            var item = await services.GetRequiredService<IContentManager>().NewAsync(TicketsCmdbConstants.Changes.ContentType);
            var start = DateTime.UtcNow.Date.AddDays(1).AddHours(22);

            item.Apply(new ChangePart
            {
                Type = ChangeType.Normal,
                Reason = "Vendor security update.",
                ImplementationPlan = "Install the update and restart.",
                BackoutPlan = "Restore the saved configuration.",
                PlannedStartUtc = start,
                PlannedEndUtc = start.AddHours(2),
                RiskAnswers = new(StringComparer.OrdinalIgnoreCase) { ["outage"] = "Yes", ["tested"] = "Yes", ["backout"] = "Yes" },
            });

            var result = await services.GetRequiredService<ITicketService>().CreateAsync(new TicketCreateRequest
            {
                Ticket = item,
                ContentType = TicketsCmdbConstants.Changes.ContentType,
                Subject = "Upgrade the edge firewall " + suffix,
                Body = "The firewall vendor published a security update.",
                DeskId = desk.ItemId,
                Channel = TicketsConstants.Channels.Agent,
                CreatedBy = new PartyRef(PartyKinds.User, adminId),
            });

            Assert.True(result.Succeeded, string.Join(" ", result.Errors));

            return (result.Ticket.ContentItemId, asset.ItemId);
        });

    private async Task SignInAsync(IPage page)
    {
        await page.GotoAsync("Login");
        await page.Locator("input[name='LoginForm.UserName']").FillAsync(_site.UserName);
        await page.Locator("input[name='LoginForm.Password']").FillAsync(_site.Password);
        await page.Locator("form:has(input[name='LoginForm.UserName']) button[type='submit']").First.ClickAsync();
        await page.WaitForURLAsync(url => !url.Contains("/Login", StringComparison.OrdinalIgnoreCase));
    }
}
