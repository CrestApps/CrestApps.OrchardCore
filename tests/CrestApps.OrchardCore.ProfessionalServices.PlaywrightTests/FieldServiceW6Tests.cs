using CrestApps.Core.Services;
using CrestApps.OrchardCore.Dispatch;
using CrestApps.OrchardCore.Dispatch.Core.Indexes;
using CrestApps.OrchardCore.Dispatch.Models;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.ProfessionalServices.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Teams.Models;
using CrestApps.OrchardCore.Teams.Services;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using CrestApps.OrchardCore.WorkOrders;
using CrestApps.OrchardCore.WorkOrders.Core.Indexes;
using CrestApps.OrchardCore.WorkOrders.Models;
using CrestApps.OrchardCore.Workforce.Models;
using CrestApps.OrchardCore.Workforce.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.ContentManagement;
using YesSql;

namespace CrestApps.OrchardCore.ProfessionalServices.PlaywrightTests;

/// <summary>
/// Field service in the browser: work order → dispatch → field execution → sign-off → billing. A dispatcher makes
/// a work order from a ticket, adds a visit, assigns a technician, moves the visit en route and on site, records the
/// customer's signature and completes the work order, which bills it as an invoice to the ticket's account.
/// </summary>
public sealed class FieldServiceW6Tests
{
    private readonly ProfessionalServicesSiteFixture _site;

    public FieldServiceW6Tests(ProfessionalServicesSiteFixture site)
    {
        _site = site;
    }

    [Fact]
    public async Task WorkOrderFromTicket_Dispatched_SignedOff_Billed()
    {
        _site.SkipWhenUnavailable();

        if (!_site.IsHosted)
        {
            Assert.Skip("W6 sets up a work order type and a technician inside the site, so it runs on the site the run hosts, not on " + ProfessionalServicesSiteFixture.SiteUrlVariable + ".");
        }

        // Arrange: an account's ticket, a fixed-price on-site type that needs a signature, and a technician.
        var suffix = Guid.NewGuid().ToString("n")[..6];
        var (ticketId, accountId, technician, visitDay) = await _site.InSiteAsync(async services =>
        {
            var contentManager = services.GetRequiredService<IContentManager>();
            var account = await contentManager.NewAsync("Account");

            account.DisplayText = "W6 Account " + suffix;
            account.Alter<global::OrchardCore.Title.Models.TitlePart>("TitlePart", part => part.Title = account.DisplayText);
            await contentManager.CreateAsync(account, VersionOptions.Published);

            var types = services.GetRequiredService<ICatalogManager<WorkOrderType>>();
            var type = await types.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

            type.Name = "W6 On-Site Repair " + suffix;
            type.BillingMode = WorkOrderBillingMode.FixedPrice;
            type.FixedPrice = 150m;
            type.RequiresSignature = true;
            await types.CreateAsync(type, TestContext.Current.CancellationToken);

            var staff = services.GetRequiredService<IStaffMemberManager>();
            var member = await staff.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

            member.DisplayName = "W6 Technician " + suffix;
            member.TimeZoneId = "America/New_York";
            member.Status = StaffStatus.Active;
            // A field team the technician works in: Dispatch books a technician only inside a published shift.
            var teams = services.GetRequiredService<ITeamManager>();
            var team = await teams.NewAsync();

            team.Name = "W6 Field " + suffix;
            team.Kind = TeamKind.Team;
            team.TimeZoneId = "UTC";
            await teams.CreateAsync(team);

            member.TimeZoneId = "UTC";
            member.TeamMemberships.Add(new TeamMembership { TeamId = team.ItemId });
            member.Capabilities.Add(DispatchConstants.TechnicianCapability);
            await staff.CreateAsync(member, TestContext.Current.CancellationToken);

            // Tomorrow's shift, 08:00 to 16:00, published.
            var today = DateOnly.FromDateTime(services.GetRequiredService<global::OrchardCore.Modules.IClock>().UtcNow);
            var tomorrow = today.AddDays(1);
            var monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
            var planning = services.GetRequiredService<ISchedulePlanningService>();
            var period = await planning.CreatePeriodAsync(team.ItemId, monday, 2, null, "w6", TestContext.Current.CancellationToken);

            Assert.True(period.Succeeded, string.Join(" ", period.Errors));

            var shift = await planning.SaveDraftShiftAsync(new DraftShift
            {
                ScenarioId = period.Value.PrimaryScenarioId,
                WorkerId = member.ItemId,
                Date = tomorrow,
                Start = tomorrow.ToDateTime(new TimeOnly(8, 0)),
                End = tomorrow.ToDateTime(new TimeOnly(16, 0)),
            }, "w6", TestContext.Current.CancellationToken);

            Assert.True(shift.Succeeded, string.Join(" ", shift.Errors));

            var published = await planning.PublishAsync(period.Value.ItemId, "w6", TestContext.Current.CancellationToken);

            Assert.True(published.Succeeded, string.Join(" ", published.Errors));

            var desk = (await services.GetRequiredService<ICatalog<TicketDesk>>().GetAllAsync(TestContext.Current.CancellationToken)).First();
            var created = await services.GetRequiredService<ITicketService>().CreateAsync(new TicketCreateRequest
            {
                Subject = "W6: the boiler makes a banging noise",
                Body = "It starts when the heating comes on. Someone has to come and look.",
                DeskId = desk.ItemId,
                AccountId = account.ContentItemId,
                Channel = TicketsConstants.Channels.Agent,
            });

            Assert.True(created.Succeeded, string.Join(" ", created.Errors));

            return (created.Ticket.ContentItemId, account.ContentItemId, member, tomorrow);
        });

        await using var context = await _site.Browser.NewContextAsync(new BrowserNewContextOptions { BaseURL = _site.SiteUrl.ToString() });
        var page = await context.NewPageAsync();
        await SignInAsync(page);

        // Act 1: the work order, from the ticket's sidebar.
        await page.GotoAsync($"Admin/ticket/{ticketId}");
        var form = page.Locator($"#ticket-work-order-{ticketId}");
        await form.Locator("select[name='typeId']").SelectOptionAsync(new SelectOptionValue { Label = "W6 On-Site Repair " + suffix });
        await form.Locator("button[type='submit']").ClickAsync();
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        var ticketPage = await page.Locator("body").InnerTextAsync();

        var workOrderId = await _site.InSiteAsync(async services => (await services.GetRequiredService<ISession>()
            .Query<WorkOrder, WorkOrderIndex>(index => index.AccountId == accountId, collection: WorkOrdersConstants.CollectionName)
            .ListAsync(TestContext.Current.CancellationToken)).Select(workOrder => workOrder.ItemId).SingleOrDefault());

        Assert.True(workOrderId is not null, $"No work order was made from the ticket: {ticketPage}");

        // Act 2: a visit, assigned to the technician tomorrow at ten.
        await page.GotoAsync($"Admin/work-orders/view/{workOrderId}");
        var workOrderPage = await page.Locator("body").InnerTextAsync();
        var addVisit = page.Locator("button:has-text('Add a visit')");

        if (await addVisit.CountAsync() > 0)
        {
            await addVisit.ClickAsync();
            await page.WaitForURLAsync(url => url.Contains("/dispatch/visits/", StringComparison.OrdinalIgnoreCase));
        }
        else
        {
            // Dispatch made the visit with the work order: it is scheduled from its page.
            var made = await _site.InSiteAsync(async services => (await services.GetRequiredService<ISession>()
                .Query<ServiceVisit, ServiceVisitIndex>(index => index.WorkOrderId == workOrderId, collection: DispatchConstants.CollectionName)
                .FirstOrDefaultAsync(TestContext.Current.CancellationToken)));

            Assert.True(made is not null, $"The work order has no visit and no Add a Visit button: {workOrderPage}");
            await page.GotoAsync($"Admin/dispatch/visits/{made.ItemId}");
        }

        await page.Locator("#assign-workers").EvaluateAsync("(select, id) => { for (const option of select.options) option.selected = option.value === id; }", technician.ItemId);
        await page.Locator("#assign-start").FillAsync(visitDay.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) + "T10:00");
        await page.Locator("form:has(#assign-workers) button[type='submit']").ClickAsync();
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        var assigned = await page.Locator("body").InnerTextAsync();

        Assert.True(await page.Locator("#visit-status").CountAsync() > 0, $"The visit can't be moved along after the assignment: {assigned}");

        // Act 3: en route, then on site.
        foreach (var status in new[] { VisitStatus.EnRoute, VisitStatus.OnSite })
        {
            await page.Locator("#visit-status").SelectOptionAsync(status.ToString());
            await page.Locator("form:has(#visit-status) button[type='submit']").ClickAsync();
            await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        }

        var visit = await _site.InSiteAsync(async services => (await services.GetRequiredService<ISession>()
            .Query<ServiceVisit, ServiceVisitIndex>(index => index.WorkOrderId == workOrderId, collection: DispatchConstants.CollectionName)
            .ListAsync(TestContext.Current.CancellationToken)).Single());

        Assert.True(visit.Status == VisitStatus.OnSite, $"The visit is {visit.Status} after the moves: {assigned}");
        Assert.Equal([technician.ItemId], visit.WorkerIds);

        // Act 4: the customer signs and the work order is completed.
        await page.GotoAsync($"Admin/work-orders/view/{workOrderId}");
        await page.Locator("form:has(input[name='name']) input[name='name']").FillAsync("Pat Customer");
        await page.Locator("button:has-text('Record signature')").ClickAsync();
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await page.Locator("button.btn-success:has-text('Complete')").ClickAsync();
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        var completedPage = await page.Locator("body").InnerTextAsync();

        // Assert: completed, signed and billed as an invoice to the ticket's account.
        var (workOrder, invoice) = await _site.InSiteAsync(async services =>
        {
            var orders = (await services.GetRequiredService<ISession>()
                .Query<WorkOrder, WorkOrderIndex>(index => index.AccountId == accountId, collection: WorkOrdersConstants.CollectionName)
                .ListAsync(TestContext.Current.CancellationToken)).ToList();

            // One work order: completing it saves no second copy.
            var item = Assert.Single(orders);
            var bill = string.IsNullOrEmpty(item.InvoiceId) ? null : await services.GetRequiredService<IInvoiceStore>().FindByIdAsync(item.InvoiceId, TestContext.Current.CancellationToken);

            return (item, bill);
        });

        Assert.True(workOrder.Status == WorkOrderStatus.Completed, $"The work order is {workOrder.Status}: {completedPage}");
        Assert.Equal("Pat Customer", Assert.Single(workOrder.Signatures).Name);
        Assert.NotNull(invoice);
        Assert.Equal(150m, invoice.Totals.Total);

        // The invoice is in the list.
        await page.GotoAsync("Admin/invoices");
        Assert.Contains(invoice.Number, await page.Locator("body").InnerTextAsync(), StringComparison.Ordinal);
    }

    private async Task SignInAsync(IPage page)
    {
        await page.GotoAsync("Login");
        await page.Locator("input[name='LoginForm.UserName']").FillAsync(_site.UserName);
        await page.Locator("input[name='LoginForm.Password']").FillAsync(_site.Password);
        await page.Locator("form:has(input[name='LoginForm.UserName']) button[type='submit']").First.ClickAsync();
        await page.WaitForURLAsync(url => !url.Contains("/Login", StringComparison.OrdinalIgnoreCase));
    }
}
