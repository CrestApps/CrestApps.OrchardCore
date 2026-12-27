using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Psa.IntegrationTests;
using CrestApps.OrchardCore.Psa.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using CrestApps.OrchardCore.TimeTracker;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Psa.PlaywrightTests;

/// <summary>
/// Workflows W7 and W2 to the invoice in the browser (WP08-T05): the administrator's ticket time, charged to an agreement
/// with an hour left and to a time and materials agreement, is submitted from My Week; another administrator opens it from
/// Time Approvals, approves the request in Approvals, and the period shows as posted. The time and materials time is among
/// the unbilled charges a draft invoice takes; the overage of the hours isn't, because Agreement Billing bills it when the
/// agreement's period closes.
/// </summary>
public sealed class TimeApprovalWorkflowTests
{
    // The Remote support stage of the Psa recipe, in the Billable and Payable categories.
    private const string RemoteSupport = "y9n478s3xgs0wf68van69ecj8q";

    private readonly PsaSiteFixture _site;

    public TimeApprovalWorkflowTests(PsaSiteFixture site)
    {
        _site = site;
    }

    [Fact]
    public async Task SubmitFromMyWeek_ApproveInApprovals_Posted()
    {
        _site.SkipWhenUnavailable();

        if (_site.Host is null)
        {
            Assert.Skip("This test sets up its time and the second administrator through the hosted site.");
        }

        // Arrange: yesterday's 45 and 30 minutes of ticket time, charged to an agreement with an hour left, and 60 minutes
        // charged to a time and materials agreement.
        var leadName = "lead" + Guid.NewGuid().ToString("n")[..6];
        var day = await ArrangeAsync(leadName);
        await using var adminContext = await _site.Browser.NewContextAsync(new BrowserNewContextOptions { BaseURL = _site.SiteUrl.ToString() });
        var admin = await adminContext.NewPageAsync();
        await SignInAsync(admin, _site.UserName, _site.Password);

        // Act: the administrator submits the week.
        var week = await admin.GotoAsync($"Admin/time/my/week?date={day:yyyy-MM-dd}");
        Assert.True(week?.Ok, $"My Week answered {week?.Status}: {await admin.Locator("body").InnerTextAsync()}");
        var before = await admin.Locator("body").InnerTextAsync();
        await admin.Locator(".action-bar-bottom button:has-text('Submit')").ClickAsync();
        await admin.WaitForLoadStateAsync(LoadState.NetworkIdle);
        var afterSubmit = await admin.Locator("body").InnerTextAsync();

        // It waits in Time Approvals with a link to its request.
        await admin.GotoAsync("Admin/time/approvals?status=Submitted");
        var list = await admin.Locator("body").InnerTextAsync();
        await admin.Locator("a.btn[href*='/time/approvals/']:has-text('View')").First.ClickAsync();
        await admin.WaitForLoadStateAsync(LoadState.NetworkIdle);
        var waiting = await admin.Locator("body").InnerTextAsync();
        var approvalUrl = admin.Url;

        // The other administrator approves the request in Approvals (the requester can't approve their own time).
        await DecideAsync(leadName);

        // The period is posted; the time and materials time is an unbilled charge.
        await admin.GotoAsync(approvalUrl);
        var approval = await admin.Locator("body").InnerTextAsync();
        await admin.GotoAsync("Admin/commerce/unbilled-charges");
        var charges = await admin.Locator("body").InnerTextAsync();

        // The list names the requester as the period recorded them when it was first opened: their staff member's name
        // then (another test links one to the administrator), or their user id when none was linked.
        var requester = await _site.Host.InTenantAsync(_site.Tenant, async services =>
        {
            var user = (User)await services.GetRequiredService<UserManager<IUser>>().FindByNameAsync(_site.UserName);
            var period = await services.GetRequiredService<CrestApps.OrchardCore.TimeTracker.Services.ITimeApprovalService>()
                .FindAsync(user.UserId, await CurrentPeriodStartAsync(services, user.UserId));

            return period?.UserName ?? user.UserId;
        });

        // Assert
        Assert.Contains("2.25 h in the period", before, StringComparison.Ordinal);
        Assert.Contains("submitted for approval", afterSubmit, StringComparison.Ordinal);
        Assert.True(list.Contains(requester, StringComparison.Ordinal), $"The submitted period of {requester} isn't listed: {list}");
        Assert.Contains("Open request", waiting, StringComparison.Ordinal);
        Assert.True(approval.Contains("Posted", StringComparison.Ordinal), $"The period isn't posted: {approval}");
        Assert.True(charges.Contains("60 min of admin", StringComparison.Ordinal), $"The time and materials time isn't listed: {charges}\nThe period: {approval}");
        Assert.DoesNotContain("15 min of admin", charges, StringComparison.Ordinal);
    }

    // The other administrator approves every pending time approval request through Approvals.
    private Task DecideAsync(string leadName)
        => _site.Host.InTenantAsync(_site.Tenant, async services =>
        {
            var user = await services.GetRequiredService<UserManager<IUser>>().FindByNameAsync(leadName);
            var principal = await services.GetRequiredService<IUserClaimsPrincipalFactory<IUser>>().CreateAsync(user);
            var approvals = services.GetRequiredService<CrestApps.OrchardCore.TimeTracker.Services.ITimeApprovalService>();
            var admin = (User)await services.GetRequiredService<UserManager<IUser>>().FindByNameAsync(_site.UserName);
            var approval = await approvals.FindAsync(admin.UserId, await CurrentPeriodStartAsync(services, admin.UserId));
            var request = await services.GetRequiredService<CrestApps.OrchardCore.Approvals.Services.IApprovalRequestManager>().FindByIdAsync(approval.ApprovalRequestId, TestContext.Current.CancellationToken);
            var decided = await services.GetRequiredService<CrestApps.OrchardCore.Approvals.Services.IApprovalService>().DecideAsync(request, principal, CrestApps.OrchardCore.Approvals.Models.ApprovalDecisionKind.Approve, "Looks right.", TestContext.Current.CancellationToken);

            Assert.True(decided.Succeeded, string.Join(" ", decided.Errors));
        });

    private static async Task<DateOnly> CurrentPeriodStartAsync(IServiceProvider services, string userId)
        => (await services.GetRequiredService<CrestApps.OrchardCore.TimeTracker.Services.ITimeApprovalService>().GetPeriodAsync(userId, DateOnly.FromDateTime(services.GetRequiredService<global::OrchardCore.Modules.IClock>().UtcNow.Date.AddDays(-1)))).Start;

    private async Task<DateOnly> ArrangeAsync(string leadName)
        => await _site.Host.InTenantAsync(_site.Tenant, async services =>
        {
            var users = services.GetRequiredService<UserManager<IUser>>();
            var admin = (User)await users.FindByNameAsync(_site.UserName);
            var created = await users.CreateAsync(new User { UserName = leadName, Email = leadName + "@example.com", EmailConfirmed = true, RoleNames = ["Administrator"] }, PsaTestHost.AdminPassword);

            Assert.True(created.Succeeded, string.Join(" ", created.Errors.Select(error => error.Description)));

            var ticket = await services.GetRequiredService<ITicketService>().CreateAsync(new TicketCreateRequest { Subject = "Printer offline", Body = "Opened by the time approval browser test." }, TestContext.Current.CancellationToken);

            Assert.True(ticket.Succeeded, string.Join("; ", ticket.Errors));

            var yesterday = services.GetRequiredService<global::OrchardCore.Modules.IClock>().UtcNow.Date.AddDays(-1);
            var agreements = services.GetRequiredService<IAgreementManager>();
            var agreement = await agreements.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

            agreement.Name = "Support block";
            agreement.AccountId = "acc-browser";
            agreement.Kind = AgreementKinds.BlockHours;
            agreement.Currency = "USD";
            agreement.TimeZoneId = "UTC";
            agreement.Status = AgreementStatus.Active;
            agreement.StartDate = DateOnly.FromDateTime(yesterday).AddDays(-30);
            agreement.Hours = new AgreementHours { Kind = AgreementHoursKind.Block, Hours = 1m };
            agreement.Entitlements = [new AgreementEntitlement { Id = "hours", Kind = EntitlementKind.Hours, Amount = 60, Period = EntitlementPeriod.Term }];
            await agreements.CreateAsync(agreement, TestContext.Current.CancellationToken);

            var materials = await agreements.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

            materials.Name = "Time and materials";
            materials.AccountId = "acc-browser";
            materials.Kind = AgreementKinds.TimeAndMaterials;
            materials.Currency = "USD";
            materials.TimeZoneId = "UTC";
            materials.Status = AgreementStatus.Active;
            materials.StartDate = agreement.StartDate;
            await agreements.CreateAsync(materials, TestContext.Current.CancellationToken);

            var tracker = services.GetRequiredService<ITimeTrackerService>();

            foreach (var (start, minutes, chargedTo) in new[] { (13, 45, agreement.ItemId), (15, 30, agreement.ItemId), (17, 60, materials.ItemId) })
            {
                var added = await tracker.AddAsync(new TimeEntry
                {
                    UserId = admin.UserId,
                    UserName = admin.UserName,
                    StageId = RemoteSupport,
                    StartUtc = DateTime.SpecifyKind(yesterday.AddHours(start), DateTimeKind.Utc),
                    EndUtc = DateTime.SpecifyKind(yesterday.AddHours(start).AddMinutes(minutes), DateTimeKind.Utc),
                    Source = TimeTrackerConstants.Sources.Ticket,
                    SourceRef = "Ticket:" + ticket.Ticket.ContentItemId,
                    ChargedTo = new RecordRef(AgreementsConstants.RecordKind, chargedTo),
                }, "admin", "Ticket work.", TestContext.Current.CancellationToken);

                Assert.True(added.Succeeded, string.Join(" ", added.Errors));
            }

            return DateOnly.FromDateTime(yesterday);
        });

    private static async Task SignInAsync(IPage page, string userName, string password)
    {
        await page.GotoAsync("Login");
        await page.Locator("input[name='LoginForm.UserName']").FillAsync(userName);
        await page.Locator("input[name='LoginForm.Password']").FillAsync(password);
        await page.Locator("form:has(input[name='LoginForm.UserName']) button[type='submit']").First.ClickAsync();
        await page.WaitForURLAsync(url => !url.Contains("/Login", StringComparison.OrdinalIgnoreCase));
    }
}
