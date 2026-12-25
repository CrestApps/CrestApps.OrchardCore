using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Invoicing;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using CrestApps.OrchardCore.TimeTracker;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell;
using OrchardCore.Modules;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Psa.IntegrationTests;

/// <summary>
/// Time approval on a real tenant (WP08-T04 and T05; workflows W7 and W2 to the invoice): ticket time charged to an
/// agreement is submitted, approved through Approvals by another administrator and posted, its overage becomes one
/// billable item that goes on a draft invoice, and approving, recalling, re-approving and posting again, also at once,
/// never make an item twice. With Agreement Billing on, which bills the overage when the agreement's period closes,
/// posting makes no item for it. The tenants turn Session Policy off before signing anyone in is needed; these tests sign no
/// one in (they run in the tenant's scope).
/// </summary>
[Collection(PsaCollection.Name)]
public sealed class TimeApprovalTests
{
    // The Remote support stage of the Psa recipe, in the Billable and Payable categories.
    private const string RemoteSupport = "y9n478s3xgs0wf68van69ecj8q";

    private static readonly string[] _features =
    [
        TimeTrackerConstants.Features.Approvals,
        AgreementsConstants.Features.Agreements,
        InvoicingConstants.Features.Billing,
    ];

    private readonly PsaTestHost _host;

    public TimeApprovalTests(PsaTestHost host)
    {
        _host = host;
    }

    [Fact]
    public async Task W2_TicketTimeOverTheBalance_PostedOnce_ToADraftInvoice()
    {
        // Arrange: an agreement with an hour left, and 45 + 30 minutes of ticket time charged to it yesterday.
        var tenant = await CreateTenantAsync(agreementBilling: false);
        var world = await WorldAsync(tenant);

        // Act
        var approval = await SubmitAndApproveAsync(tenant, world);
        var item = Assert.Single(await ItemsAsync(tenant));
        var invoice = await _host.InTenantAsync(tenant, async services =>
        {
            var manager = services.GetRequiredService<IInvoiceManager>();
            var draft = await manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

            draft.Currency = "USD";
            draft.BillTo = new DocumentParty
            {
                Party = new CrestApps.OrchardCore.Parties.Models.PartyRef("Account", "acc-w2"),
                Contact = new CrestApps.OrchardCore.Addresses.Models.ContactInfo { Name = "Contoso", Email = "ap@contoso.example" },
            };
            await manager.CreateAsync(draft, TestContext.Current.CancellationToken);

            var added = await services.GetRequiredService<IBillingService>().AddToInvoiceAsync(draft.ItemId, "charges", [item.ItemId], new BillableQuery(), TestContext.Current.CancellationToken);

            Assert.True(added.Succeeded, string.Join(" ", added.Errors));

            return added.Invoice;
        });

        // Assert
        Assert.Equal(TimeApprovalStatus.Posted, approval.Status);
        Assert.Equal((world.Second, 0.25m, 125m, "USD", "Account", "acc-w2"), (item.SourceId, item.Quantity, item.UnitPrice, item.Currency, item.Party.Kind, item.Party.Id));
        var line = Assert.Single(invoice.Lines, candidate => candidate.SourceId == item.ItemId);
        Assert.Equal(31.25m, Math.Round(line.Quantity * line.UnitPrice, 2));
    }

    [Fact]
    public async Task WithAgreementBilling_TheOverageIsLeftToTheAgreement()
    {
        // Arrange
        var tenant = await CreateTenantAsync(agreementBilling: true);
        var world = await WorldAsync(tenant);

        // Act
        var approval = await SubmitAndApproveAsync(tenant, world);

        // Assert
        Assert.Equal(TimeApprovalStatus.Posted, approval.Status);
        Assert.Empty(await ItemsAsync(tenant));
    }

    [Fact]
    public async Task Reapprove_NoDuplicates()
    {
        // Arrange
        var tenant = await CreateTenantAsync(agreementBilling: false);
        var world = await WorldAsync(tenant);
        var approval = await SubmitAndApproveAsync(tenant, world);

        // Act: recall, approve again, and post twice more.
        var recalled = await _host.InTenantAsync(tenant, services => services.GetRequiredService<ITimeApprovalService>().RecallAsync(approval.ItemId, "admin", "Check the hours.", TestContext.Current.CancellationToken));
        var withdrawn = await ItemsAsync(tenant);
        var again = await SubmitAndApproveAsync(tenant, world);
        await _host.InTenantAsync(tenant, services => services.GetRequiredService<ITimeEntryPostingService>().PostAsync(approval.ItemId, TestContext.Current.CancellationToken));
        await _host.InTenantAsync(tenant, services => services.GetRequiredService<ITimeEntryPostingService>().PostAsync(approval.ItemId, TestContext.Current.CancellationToken));

        // Assert
        Assert.True(recalled.Succeeded, string.Join(" ", recalled.Errors));
        Assert.Empty(withdrawn);
        Assert.Equal((approval.ItemId, TimeApprovalStatus.Posted), (again.ItemId, again.Status));
        Assert.Equal(world.Second, Assert.Single(await ItemsAsync(tenant)).SourceId);
    }

    [Fact]
    public async Task ParallelApprovalsAndPostings_EachItemOnce()
    {
        // Arrange: two people's time on the same agreement, both submitted.
        var tenant = await CreateTenantAsync(agreementBilling: false);
        var world = await WorldAsync(tenant);
        var lead = await LeadAsync(tenant);
        var leadEntry = await AddEntryAsync(tenant, lead.UserId, "lead", world.Ticket, world.AgreementId, world.Day.AddHours(19), 50);
        var first = await SubmitAsync(tenant, world.AdminId, world.Day);
        var second = await SubmitAsync(tenant, lead.UserId, world.Day);

        // Act: both approved at once, then each posted four times at once.
        await Task.WhenAll(
            _host.InTenantAsync(tenant, services => services.GetRequiredService<ITimeApprovalService>().ApproveAsync(first.ItemId, "manager", null, TestContext.Current.CancellationToken)),
            _host.InTenantAsync(tenant, services => services.GetRequiredService<ITimeApprovalService>().ApproveAsync(second.ItemId, "manager", null, TestContext.Current.CancellationToken)));
        await Task.WhenAll(Enumerable.Range(0, 4).SelectMany(_ => new[] { first.ItemId, second.ItemId }).Select(id =>
            _host.InTenantAsync(tenant, services => services.GetRequiredService<ITimeEntryPostingService>().PostAsync(id, TestContext.Current.CancellationToken))));
        var items = await ItemsAsync(tenant);

        // Assert: one item per billed entry, never two.
        Assert.Equal(items.Count, items.Select(item => item.SourceId).Distinct(StringComparer.Ordinal).Count());
        Assert.Contains(items, item => item.SourceId == leadEntry);
        Assert.Contains(items, item => item.SourceId == world.Second);
    }

    [Fact]
    public async Task W7_SubmitThenApproveThroughApprovals_Posts()
    {
        // Arrange
        var tenant = await CreateTenantAsync(agreementBilling: false);
        var world = await WorldAsync(tenant);
        var lead = await LeadAsync(tenant);
        var submitted = await SubmitAsync(tenant, world.AdminId, world.Day);

        // Act: another administrator approves the request in Approvals; posting runs once the decision is saved.
        var decided = await _host.InTenantAsync(tenant, async services =>
        {
            var request = await services.GetRequiredService<IApprovalRequestManager>().FindByIdAsync(submitted.ApprovalRequestId, TestContext.Current.CancellationToken);
            var user = await services.GetRequiredService<UserManager<IUser>>().FindByIdAsync(lead.UserId);
            var principal = await services.GetRequiredService<IUserClaimsPrincipalFactory<IUser>>().CreateAsync(user);

            return await services.GetRequiredService<IApprovalService>().DecideAsync(request, principal, ApprovalDecisionKind.Approve, "Looks right.", TestContext.Current.CancellationToken);
        });
        var approval = await _host.InTenantAsync(tenant, services => services.GetRequiredService<ITimeApprovalService>().FindByIdAsync(submitted.ItemId, TestContext.Current.CancellationToken));

        // Assert
        Assert.True(decided.Succeeded, string.Join(" ", decided.Errors));
        Assert.Equal(ApprovalStatus.Approved, decided.Request.Status);
        Assert.Equal((TimeApprovalStatus.Posted, TimeApprovalSources.Approvals, "Looks right."), (approval.Status, approval.ApprovedThrough, approval.DecisionNote));
        Assert.Single(await ItemsAsync(tenant));
    }

    // The Psa recipe turns Agreement Billing on.
    private async Task<PsaTenant> CreateTenantAsync(bool agreementBilling)
    {
        var tenant = await _host.CreateTenantAsync(_features);

        if (!agreementBilling)
        {
            await _host.InTenantAsync(tenant, async services =>
            {
                var features = services.GetRequiredService<IShellFeaturesManager>();

                await features.DisableFeaturesAsync((await features.GetEnabledFeaturesAsync()).Where(feature => feature.Id == AgreementInvoicingConstants.Features.Area).ToList(), force: true);
            });
        }

        return tenant;
    }

    private async Task<TimeApproval> SubmitAndApproveAsync(PsaTenant tenant, World world)
    {
        var submitted = await SubmitAsync(tenant, world.AdminId, world.Day);
        var approved = await _host.InTenantAsync(tenant, services => services.GetRequiredService<ITimeApprovalService>().ApproveAsync(submitted.ItemId, "manager", null, TestContext.Current.CancellationToken));

        Assert.True(approved.Succeeded, string.Join(" ", approved.Errors));

        return await _host.InTenantAsync(tenant, services => services.GetRequiredService<ITimeApprovalService>().FindByIdAsync(submitted.ItemId, TestContext.Current.CancellationToken));
    }

    private async Task<TimeApproval> SubmitAsync(PsaTenant tenant, string userId, DateTime day)
    {
        var result = await _host.InTenantAsync(tenant, services => services.GetRequiredService<ITimeApprovalService>().SubmitAsync(
            userId,
            DateOnly.FromDateTime(day),
            null,
            TestContext.Current.CancellationToken));

        Assert.True(result.Succeeded, string.Join(" ", result.Errors));

        return result.Approval;
    }

    // A ticket, an agreement of acc-w2 with an hour (a block, rounding none), and the admin's 45 and 30 minutes on the
    // ticket yesterday, charged to the agreement: the second entry is 15 minutes over the balance.
    private async Task<World> WorldAsync(PsaTenant tenant)
    {
        var (adminId, ticketId, agreementId, day) = await _host.InTenantAsync(tenant, async services =>
        {
            var admin = await services.GetRequiredService<UserManager<IUser>>().FindByNameAsync(PsaTestHost.AdminUserName);
            var ticket = await services.GetRequiredService<ITicketService>().CreateAsync(new TicketCreateRequest { Subject = "Printer offline", Body = "Opened by the time approval tests." }, TestContext.Current.CancellationToken);

            Assert.True(ticket.Succeeded, string.Join("; ", ticket.Errors));

            var now = services.GetRequiredService<IClock>().UtcNow;
            var yesterday = now.Date.AddDays(-1);
            var manager = services.GetRequiredService<IAgreementManager>();
            var agreement = await manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

            agreement.Name = "Support block";
            agreement.AccountId = "acc-w2";
            agreement.Kind = AgreementKinds.BlockHours;
            agreement.Currency = "USD";
            agreement.TimeZoneId = "UTC";
            agreement.Status = AgreementStatus.Active;
            agreement.StartDate = DateOnly.FromDateTime(yesterday).AddDays(-30);
            agreement.Hours = new AgreementHours { Kind = AgreementHoursKind.Block, Hours = 1m, RoundingMinutes = 0 };
            agreement.Entitlements = [new AgreementEntitlement { Id = "hours", Kind = EntitlementKind.Hours, Amount = 60, Period = EntitlementPeriod.Term }];
            await manager.CreateAsync(agreement, TestContext.Current.CancellationToken);

            return (((User)admin).UserId, ticket.Ticket.ContentItemId, agreement.ItemId, yesterday);
        });

        await AddEntryAsync(tenant, adminId, PsaTestHost.AdminUserName, ticketId, agreementId, day.AddHours(13), 45);
        var second = await AddEntryAsync(tenant, adminId, PsaTestHost.AdminUserName, ticketId, agreementId, day.AddHours(15), 30);

        return new World(adminId, ticketId, agreementId, day, second);
    }

    private Task<string> AddEntryAsync(PsaTenant tenant, string userId, string userName, string ticketId, string agreementId, DateTime startUtc, int minutes)
        => _host.InTenantAsync(tenant, async services =>
        {
            var added = await services.GetRequiredService<ITimeTrackerService>().AddAsync(new TimeEntry
            {
                UserId = userId,
                UserName = userName,
                StageId = RemoteSupport,
                StartUtc = DateTime.SpecifyKind(startUtc, DateTimeKind.Utc),
                EndUtc = DateTime.SpecifyKind(startUtc.AddMinutes(minutes), DateTimeKind.Utc),
                Source = TimeTrackerConstants.Sources.Ticket,
                SourceRef = "Ticket:" + ticketId,
                ChargedTo = new RecordRef(AgreementsConstants.RecordKind, agreementId),
            }, "admin", "Ticket work.", TestContext.Current.CancellationToken);

            Assert.True(added.Succeeded, string.Join(" ", added.Errors));

            return added.Entry.ItemId;
        });

    // A second administrator, who may decide the admin's time.
    private Task<User> LeadAsync(PsaTenant tenant)
        => _host.InTenantAsync(tenant, async services =>
        {
            var users = services.GetRequiredService<UserManager<IUser>>();
            var lead = new User { UserName = "lead", Email = "lead@example.com", EmailConfirmed = true, RoleNames = ["Administrator"] };
            var created = await users.CreateAsync(lead, PsaTestHost.AdminPassword);

            Assert.True(created.Succeeded, string.Join(" ", created.Errors.Select(error => error.Description)));

            return (User)await users.FindByNameAsync("lead");
        });

    private Task<List<BillableItem>> ItemsAsync(PsaTenant tenant)
        => _host.InTenantAsync(tenant, async services => (await services.GetRequiredService<IBillableItemManager>().GetAllAsync(TestContext.Current.CancellationToken))
            .Where(item => item.SourceType == TimeTrackerConstants.EntryRecordKind)
            .ToList());

    private sealed record World(string AdminId, string Ticket, string AgreementId, DateTime Day, string Second);
}
