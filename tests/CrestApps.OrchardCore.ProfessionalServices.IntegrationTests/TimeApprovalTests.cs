using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Invoicing;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Rates.Models;
using CrestApps.OrchardCore.Rates.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using CrestApps.OrchardCore.TimeTracker;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.ProfessionalServices.IntegrationTests;

/// <summary>
/// Time approval on a real tenant: ticket time charged to a time and materials agreement is submitted, approved through
/// Approvals by another administrator and posted, each entry becomes one billable item that goes on a draft invoice, and
/// approving, recalling, re-approving and posting again, also at once, never make an item twice. Ticket time over an
/// agreement's hours makes no item at all: Agreement Billing bills it. These tests sign no one in (they run in the
/// tenant's scope).
/// </summary>
[Collection(ProfessionalServicesCollection.Name)]
public sealed class TimeApprovalTests
{
    // The Remote support stage of the Professional Services recipe, in the Billable and Payable categories.
    private const string RemoteSupport = "y9n478s3xgs0wf68van69ecj8q";

    private static readonly string[] _features =
    [
        TimeTrackerConstants.Features.Approvals,
        AgreementInvoicingConstants.Features.Area,
    ];

    private readonly ProfessionalServicesTestHost _host;

    public TimeApprovalTests(ProfessionalServicesTestHost host)
    {
        _host = host;
    }

    [Fact]
    public async Task TicketTime_PostedOnce_ToADraftInvoice()
    {
        // Arrange: 45 + 30 minutes of ticket time charged to a time and materials agreement yesterday.
        var tenant = await _host.CreateTenantAsync(_features);
        var world = await WorldAsync(tenant);

        // Act
        var approval = await SubmitAndApproveAsync(tenant, world);
        var items = await ItemsAsync(tenant);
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

            var added = await services.GetRequiredService<IBillingService>().AddToInvoiceAsync(draft.ItemId, "charges", [.. items.Select(item => item.ItemId)], new BillableQuery(), TestContext.Current.CancellationToken);

            Assert.True(added.Succeeded, string.Join(" ", added.Errors));

            return added.Invoice;
        });

        // Assert
        Assert.Equal(TimeApprovalStatus.Posted, approval.Status);
        Assert.Equal([(world.First, 0.75m), (world.Second, 0.5m)], items.OrderByDescending(item => item.Quantity).Select(item => (item.SourceId, item.Quantity)));
        Assert.All(items, item => Assert.Equal((125m, "USD", "Account", "acc-w2"), (item.UnitPrice, item.Currency, item.Party.Kind, item.Party.Id)));
        Assert.All(items, item => Assert.Single(invoice.Lines, line => line.SourceId == item.ItemId));
        Assert.Equal(156.25m, Math.Round(invoice.Lines.Sum(line => line.Quantity * line.UnitPrice), 2));
    }

    [Fact]
    public async Task TicketTimeOverTheAgreementsHours_MakesNoItem()
    {
        // Arrange: an agreement with a block of one hour, and 45 + 30 minutes of ticket time charged to it yesterday.
        var tenant = await _host.CreateTenantAsync(_features);
        var world = await WorldAsync(tenant, agreement =>
        {
            agreement.Kind = AgreementKinds.BlockHours;
            agreement.Hours = new AgreementHours { Kind = AgreementHoursKind.Block, Hours = 1m, RoundingMinutes = 0 };
            agreement.Entitlements = [new AgreementEntitlement { Id = "hours", Kind = EntitlementKind.Hours, Amount = 60, Period = EntitlementPeriod.Term }];
        });

        // Act
        var approval = await SubmitAndApproveAsync(tenant, world);
        await _host.InTenantAsync(tenant, services => services.GetRequiredService<ITimeEntryPostingService>().PostAsync(approval.ItemId, TestContext.Current.CancellationToken));
        var balance = await _host.InTenantAsync(tenant, async services =>
        {
            var agreement = await services.GetRequiredService<IAgreementManager>().FindByIdAsync(world.AgreementId, TestContext.Current.CancellationToken);

            return Assert.Single(await services.GetRequiredService<IAgreementBalanceService>().GetEntitlementBalancesAsync(agreement, DateOnly.FromDateTime(world.Day), TestContext.Current.CancellationToken));
        });

        // Assert: the time is approved and posted, and the agreement counts all of it, the quarter of an hour over
        // included, which Agreement Billing bills once the period closed.
        Assert.Equal(TimeApprovalStatus.Posted, approval.Status);
        Assert.Empty(await ItemsAsync(tenant));
        Assert.Equal((75m, 15m), (balance.Current.Used, balance.Current.Overage));
    }

    [Theory]
    [InlineData("USD", 125)]
    [InlineData("EUR", 110)]
    public async Task DefaultRateCardsInTwoCurrencies_PriceTheTimeInTheAgreementsCurrency(string currency, int expected)
    {
        // Arrange: the recipe's default card in dollars, one in euros beside it, and a customer with no card of their own.
        var tenant = await _host.CreateTenantAsync(_features);
        await _host.InTenantAsync(tenant, async services =>
        {
            var manager = services.GetRequiredService<IRateCardManager>();
            var card = await manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

            card.Name = "Standard (EUR)";
            card.Currency = "EUR";
            card.EffectiveFrom = new DateOnly(2020, 1, 1);
            card.DefaultRate = 110m;
            card.Status = RateCardStatus.Active;

            var validation = await manager.ValidateAsync(card, TestContext.Current.CancellationToken);

            Assert.True(validation.Succeeded, string.Join(" ", validation.Errors.Select(error => error.ErrorMessage)));

            await manager.CreateAsync(card, TestContext.Current.CancellationToken);
        });
        var world = await WorldAsync(tenant, agreement => agreement.Currency = currency);

        // Act
        var approval = await SubmitAndApproveAsync(tenant, world);

        // Assert: the whole period is posted, each entry at the rate of the card in the agreement's currency.
        Assert.Null(approval.PostingError);
        Assert.Equal(TimeApprovalStatus.Posted, approval.Status);
        Assert.Equal([((decimal)expected, currency), ((decimal)expected, currency)], (await ItemsAsync(tenant)).Select(item => (item.UnitPrice, item.Currency)));
    }

    [Fact]
    public async Task Reapprove_NoDuplicates()
    {
        // Arrange
        var tenant = await _host.CreateTenantAsync(_features);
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
        Assert.Equal(new[] { world.First, world.Second }.Order(StringComparer.Ordinal), (await ItemsAsync(tenant)).Select(item => item.SourceId).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task ParallelApprovalsAndPostings_EachItemOnce()
    {
        // Arrange: two people's time on the same agreement, both submitted.
        var tenant = await _host.CreateTenantAsync(_features);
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

        // Assert: one item per entry, never two.
        Assert.Equal(new[] { world.First, world.Second, leadEntry }.Order(StringComparer.Ordinal), items.Select(item => item.SourceId).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task SubmitThenApproveThroughApprovals_Posts()
    {
        // Arrange
        var tenant = await _host.CreateTenantAsync(_features);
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
        Assert.Equal(2, (await ItemsAsync(tenant)).Count);
    }

    private async Task<TimeApproval> SubmitAndApproveAsync(TestTenant tenant, World world)
    {
        var submitted = await SubmitAsync(tenant, world.AdminId, world.Day);
        var approved = await _host.InTenantAsync(tenant, services => services.GetRequiredService<ITimeApprovalService>().ApproveAsync(submitted.ItemId, "manager", null, TestContext.Current.CancellationToken));

        Assert.True(approved.Succeeded, string.Join(" ", approved.Errors));

        return await _host.InTenantAsync(tenant, services => services.GetRequiredService<ITimeApprovalService>().FindByIdAsync(submitted.ItemId, TestContext.Current.CancellationToken));
    }

    private async Task<TimeApproval> SubmitAsync(TestTenant tenant, string userId, DateTime day)
    {
        var result = await _host.InTenantAsync(tenant, services => services.GetRequiredService<ITimeApprovalService>().SubmitAsync(
            userId,
            DateOnly.FromDateTime(day),
            null,
            TestContext.Current.CancellationToken));

        Assert.True(result.Succeeded, string.Join(" ", result.Errors));

        return result.Approval;
    }

    // A ticket, a time and materials agreement of acc-w2 unless the test makes it another one, and the admin's 45 and 30
    // minutes on the ticket yesterday, charged to the agreement.
    private async Task<World> WorldAsync(TestTenant tenant, Action<Agreement> change = null)
    {
        var (adminId, ticketId, agreementId, day) = await _host.InTenantAsync(tenant, async services =>
        {
            var admin = await services.GetRequiredService<UserManager<IUser>>().FindByNameAsync(TestSiteLogin.UserName);
            var ticket = await services.GetRequiredService<ITicketService>().CreateAsync(new TicketCreateRequest { Subject = "Printer offline", Body = "Opened by the time approval tests." }, TestContext.Current.CancellationToken);

            Assert.True(ticket.Succeeded, string.Join("; ", ticket.Errors));

            var now = services.GetRequiredService<IClock>().UtcNow;
            var yesterday = now.Date.AddDays(-1);
            var manager = services.GetRequiredService<IAgreementManager>();
            var agreement = await manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

            agreement.Name = "Support";
            agreement.AccountId = "acc-w2";
            agreement.Kind = AgreementKinds.TimeAndMaterials;
            agreement.Currency = "USD";
            agreement.TimeZoneId = "UTC";
            agreement.Status = AgreementStatus.Active;
            agreement.StartDate = DateOnly.FromDateTime(yesterday).AddDays(-30);
            change?.Invoke(agreement);
            await manager.CreateAsync(agreement, TestContext.Current.CancellationToken);

            return (((User)admin).UserId, ticket.Ticket.ContentItemId, agreement.ItemId, yesterday);
        });

        var first = await AddEntryAsync(tenant, adminId, TestSiteLogin.UserName, ticketId, agreementId, day.AddHours(13), 45);
        var second = await AddEntryAsync(tenant, adminId, TestSiteLogin.UserName, ticketId, agreementId, day.AddHours(15), 30);

        return new World(adminId, ticketId, agreementId, day, first, second);
    }

    private Task<string> AddEntryAsync(TestTenant tenant, string userId, string userName, string ticketId, string agreementId, DateTime startUtc, int minutes)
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
    private Task<User> LeadAsync(TestTenant tenant)
        => _host.InTenantAsync(tenant, async services =>
        {
            var users = services.GetRequiredService<UserManager<IUser>>();
            var lead = new User { UserName = "lead", Email = "lead@example.com", EmailConfirmed = true, RoleNames = ["Administrator"] };
            var created = await users.CreateAsync(lead, TestSiteLogin.Password);

            Assert.True(created.Succeeded, string.Join(" ", created.Errors.Select(error => error.Description)));

            return (User)await users.FindByNameAsync("lead");
        });

    private Task<List<BillableItem>> ItemsAsync(TestTenant tenant)
        => _host.InTenantAsync(tenant, async services => (await services.GetRequiredService<IBillableItemManager>().GetAllAsync(TestContext.Current.CancellationToken))
            .Where(item => item.SourceType == TimeTrackerConstants.EntryRecordKind)
            .ToList());

    private sealed record World(string AdminId, string Ticket, string AgreementId, DateTime Day, string First, string Second);
}
