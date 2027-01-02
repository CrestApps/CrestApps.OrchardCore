using System.Security.Claims;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Core.Indexes;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Invoicing.Core;
using CrestApps.OrchardCore.Invoicing.Core.Indexes;
using CrestApps.OrchardCore.Invoicing.Migrations;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Projects;
using CrestApps.OrchardCore.Projects.Core.Indexes;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.ResourcePlanning;
using CrestApps.OrchardCore.ResourcePlanning.Core.Indexes;
using CrestApps.OrchardCore.ResourcePlanning.Models;
using CrestApps.OrchardCore.ServiceLevels;
using CrestApps.OrchardCore.ServiceLevels.Core.Indexes;
using CrestApps.OrchardCore.ServiceLevels.Models;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Tickets.Core.Indexes;
using CrestApps.OrchardCore.Tickets.Models;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement;
using YesSql;

namespace CrestApps.OrchardCore.Tests.Architecture.Isolation;

/// <summary>
/// Two customer accounts, A and B, on one SQLite database: a staff user for each scoped to that account's desk, a
/// portal user (account administrator) of each, and records of both (tickets, invoices, agreements). A probe lists
/// records the way a page, API, data set or tool does, as one of the users; <see cref="AssertNoForeignRecordsAsync"/>
/// runs it as every user and fails when a user sees a record of the other account.
/// </summary>
/// <remarks>
/// Each record family adds its probes to <see cref="IsolationProbes"/>. A probe calls the production filter (the access
/// service, the scope filter, the store's query), never a copy of it, so removing the filter makes the harness fail.
/// </remarks>
internal sealed class IsolationWorld : IAsyncDisposable
{
    public const string SideA = "A";
    public const string SideB = "B";

    public const string AccountA = "account-a";
    public const string AccountB = "account-b";

    public static readonly TicketDesk DeskA = new() { ItemId = "desk-a", Name = "Desk A", Audience = TicketDeskAudience.Customers };
    public static readonly TicketDesk DeskB = new() { ItemId = "desk-b", Name = "Desk B", Audience = TicketDeskAudience.Customers };

    private readonly Dictionary<string, string> _owners = new(StringComparer.Ordinal);

    private IsolationWorld(CalendarTestHarness harness)
    {
        Harness = harness;
        Users =
        [
            new("staff-a", SideA, IsolationUserKind.Staff, CalendarTestHarness.User("staff-a", TicketsPermissions.ForDesk(TicketOperation.ViewAll, DeskA).Name, AgreementsPermissions.ViewAccountAgreements.Name, InvoicingPermissions.ViewAccountInvoices.Name, ProjectsPermissions.ViewOwnProjects.Name, ResourcePlanningPermissions.ViewResourcePlans.Name)),
            new("staff-b", SideB, IsolationUserKind.Staff, CalendarTestHarness.User("staff-b", TicketsPermissions.ForDesk(TicketOperation.ViewAll, DeskB).Name, AgreementsPermissions.ViewAccountAgreements.Name, InvoicingPermissions.ViewAccountInvoices.Name, ProjectsPermissions.ViewOwnProjects.Name, ResourcePlanningPermissions.ViewResourcePlans.Name)),
            new("portal-a", SideA, IsolationUserKind.Portal, CalendarTestHarness.User("portal-a")),
            new("portal-b", SideB, IsolationUserKind.Portal, CalendarTestHarness.User("portal-b")),
        ];
    }

    /// <summary>
    /// Gets the database and services.
    /// </summary>
    public CalendarTestHarness Harness { get; }

    /// <summary>
    /// Gets the users every probe runs as.
    /// </summary>
    public IReadOnlyList<IsolationUser> Users { get; }

    /// <summary>
    /// Gets the accounts a member of staff looks after (plan 16.2, "my accounts"): staff-a is account A's account manager
    /// and staff-b is on account B's team, as the Account Team feature's index finds them. Portal users look after none.
    /// </summary>
    public static global::CrestApps.OrchardCore.Accounts.Services.IAccountScopeService AccountScopes()
    {
        var scopes = new Mock<global::CrestApps.OrchardCore.Accounts.Services.IAccountScopeService>();

        scopes.Setup(value => value.GetAccountIdsAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string userId, CancellationToken _) => (IReadOnlyCollection<string>)(userId switch
            {
                "staff-a" => [AccountA],
                "staff-b" => [AccountB],
                _ => Array.Empty<string>(),
            }));

        return scopes.Object;
    }

    /// <summary>
    /// Gets the account a side's users belong to.
    /// </summary>
    public static string AccountOf(string side)
        => side == SideA ? AccountA : AccountB;

    /// <summary>
    /// Gets the desk a side's tickets are on.
    /// </summary>
    public static TicketDesk DeskOf(string side)
        => side == SideA ? DeskA : DeskB;

    /// <summary>
    /// Builds the world: the database with the index tables of every probed family, and the records of both accounts.
    /// </summary>
    public static async Task<IsolationWorld> CreateAsync()
    {
        var harness = await CalendarTestHarness.CreateAsync(
            configure: null,
            createSchema: async schema =>
            {
                await TicketIndexSchema.CreateAsync(schema);
                await AgreementsIndexSchema.CreateAsync(schema);
                await new InvoicingMigrations { SchemaBuilder = schema }.CreateAsync();
                await ServiceLevelsIndexSchema.CreateAsync(schema);
                await ProjectsIndexSchema.CreateAsync(schema);
                await ResourcePlanningIndexSchema.CreateAsync(schema);

                // WP15-T01: the records of the professional services data sets.
                await ProfessionalServicesDataSetWorld.CreateSchemaAsync(schema);
            },
            indexProviders: [new TicketIndexProvider(), new AgreementIndexProvider(), new InvoiceIndexProvider(), new ServiceLevelTimerIndexProvider(), new ProjectIndexProvider(), new ProjectMemberIndexProvider(), new ProjectTaskIndexProvider(), new AllocationIndexProvider(), .. ProfessionalServicesDataSetWorld.IndexProviders],
            collections: [AgreementsConstants.CollectionName, InvoicingConstants.CollectionName, ServiceLevelsConstants.CollectionName, ProjectsConstants.CollectionName, ResourcePlanningConstants.CollectionName, .. ProfessionalServicesDataSetWorld.Collections]);

        var world = new IsolationWorld(harness);

        await world.SeedAsync();
        await ProfessionalServicesDataSetWorld.SeedAsync(world);

        return world;
    }

    /// <summary>
    /// Runs a probe as every user and fails when one sees a record of the other account. A probe that finds nothing
    /// for anyone fails too, so a broken probe can't pass by seeing nothing.
    /// </summary>
    public async Task AssertNoForeignRecordsAsync(IIsolationProbe probe)
    {
        var seenAny = false;
        var leaks = new List<string>();

        foreach (var user in Users)
        {
            var ids = await Harness.RunAsync(services => probe.ListAsync(this, user, services), commit: false);

            foreach (var id in ids)
            {
                seenAny = true;

                if (!_owners.TryGetValue(id, out var side))
                {
                    leaks.Add($"{user.UserId} saw '{id}', which no account owns");
                }
                else if (side != user.Side)
                {
                    leaks.Add($"{user.UserId} ({user.Side}) saw '{id}' of account {side}");
                }
            }
        }

        Assert.True(seenAny, $"The probe {probe.Name} found no record for any user.");
        Assert.True(leaks.Count == 0, $"The probe {probe.Name} leaked: {string.Join("; ", leaks)}");
    }

    /// <summary>
    /// Records which side owns a record a probe makes for itself, such as a person's expense report.
    /// </summary>
    /// <param name="id">The record's id.</param>
    /// <param name="side">Its side.</param>
    public void Claim(string id, string side)
        => _owners[id] = side;

    /// <summary>
    /// Gets the side that owns a record, or <see langword="null"/> when no side does.
    /// </summary>
    /// <param name="id">The record's id.</param>
    public string SideOf(string id)
        => _owners.GetValueOrDefault(id);

    public ValueTask DisposeAsync()
        => Harness.DisposeAsync();

    private Task SeedAsync()
        => Harness.RunAsync(async services =>
        {
            var session = services.GetRequiredService<ISession>();

            foreach (var side in new[] { SideA, SideB })
            {
                var letter = side.ToLowerInvariant();
                var portalUser = "portal-" + letter;

                // Tickets: two the portal user filed for the account, one another member filed, on the account's desk.
                await session.SaveAsync(Ticket($"ticket-{letter}1", side, portalUser));
                await session.SaveAsync(Ticket($"ticket-{letter}2", side, portalUser));
                await session.SaveAsync(Ticket($"ticket-{letter}3", side, "member-" + letter));

                // A completed service-level target of each ticket, for the attainment data set.
                foreach (var number in new[] { 1, 2, 3 })
                {
                    await session.SaveAsync(Timer($"ticket-{letter}{number}"), false, ServiceLevelsConstants.CollectionName, TestContext.Current.CancellationToken);
                }

                // Invoices: one issued to the account, and a draft the customer must not see yet (still the account's).
                await session.SaveAsync(Invoice($"invoice-{letter}1", side, issued: true), false, InvoicingConstants.CollectionName, TestContext.Current.CancellationToken);
                await session.SaveAsync(Invoice($"invoice-{letter}2", side, issued: false), false, InvoicingConstants.CollectionName, TestContext.Current.CancellationToken);

                // Agreements of the account.
                await session.SaveAsync(Agreement($"agreement-{letter}1", side, AgreementStatus.Active), false, AgreementsConstants.CollectionName, TestContext.Current.CancellationToken);
                await session.SaveAsync(Agreement($"agreement-{letter}2", side, AgreementStatus.Draft), false, AgreementsConstants.CollectionName, TestContext.Current.CancellationToken);

                // Projects of the account (WP09): one the side's staff user manages, one they are on the team of, each
                // with a task.
                await session.SaveAsync(Project($"project-{letter}1", side, manager: "staff-" + letter, member: null), false, ProjectsConstants.CollectionName, TestContext.Current.CancellationToken);
                await session.SaveAsync(Project($"project-{letter}2", side, manager: "manager-" + letter, member: "staff-" + letter), false, ProjectsConstants.CollectionName, TestContext.Current.CancellationToken);
                await session.SaveAsync(ProjectTask($"task-{letter}1", $"project-{letter}1", side), false, ProjectsConstants.CollectionName, TestContext.Current.CancellationToken);
                await session.SaveAsync(ProjectTask($"task-{letter}2", $"project-{letter}2", side), false, ProjectsConstants.CollectionName, TestContext.Current.CancellationToken);

                // Allocations (WP10): the hours of the person the side's staff user manages.
                await session.SaveAsync(Allocation($"allocation-{letter}1", side), false, ResourcePlanningConstants.CollectionName, TestContext.Current.CancellationToken);
            }
        });

    private ContentItem Ticket(string id, string side, string requesterUserId)
    {
        _owners[id] = side;

        var item = new ContentItem
        {
            ContentItemId = id,
            ContentType = TicketsConstants.DefaultContentType,
            Latest = true,
            Published = true,
            DisplayText = id,
            CreatedUtc = CalendarTestHarness.Now,
            ModifiedUtc = CalendarTestHarness.Now,
        };

        item.Apply(new TicketPart
        {
            Number = id,
            DeskId = DeskOf(side).ItemId,
            AccountId = AccountOf(side),
            Requester = new PartyRef(PartyKinds.User, requesterUserId),
            StatusCategory = TicketStatusCategory.Open,
            PriorityRank = 2,
        });

        return item;
    }

    private static ServiceLevelTimer Timer(string ticketId)
        => new()
        {
            ItemId = "timer-" + ticketId,
            Subject = new RecordRef(TicketsConstants.RecordKind, ticketId),
            Metric = ServiceLevelMetrics.Resolution,
            State = ServiceLevelTimerState.Completed,
            StartedUtc = CalendarTestHarness.Now.AddHours(-2),
            EndedUtc = CalendarTestHarness.Now,
            TargetSeconds = 3600,
            ElapsedSeconds = 1800,
        };

    private Invoice Invoice(string id, string side, bool issued)
    {
        _owners[id] = side;

        return new Invoice
        {
            ItemId = id,
            Number = id,
            Status = issued ? InvoiceStatus.Open : InvoiceStatus.Draft,
            IssuedUtc = issued ? CalendarTestHarness.Now : null,
            CreatedUtc = CalendarTestHarness.Now,
            Currency = "USD",
            BillTo = new DocumentParty { Party = new PartyRef(PartyKinds.Account, AccountOf(side)) },

            // A line and a tax, for the invoice lines and taxes data sets.
            Lines = [new DocumentLine { Id = $"{id}-line", Description = "Managed services", Quantity = 1, UnitPrice = 100m }],
            Taxes = [new DocumentTax { Name = "Sales tax", Rate = 0.1m, TaxableAmount = 100m, TaxAmount = 10m }],

            // A payment the ledger mirrored, for the invoice payments data set (professional services review-kpi).
            History = issued
                ? [new DocumentEvent { Id = $"{id}-payment", Kind = DocumentEventKinds.Payment, CreatedUtc = CalendarTestHarness.Now, Amount = 50m, ReferenceType = InvoicingConstants.TransactionEventReferenceType, ReferenceId = $"{id}-payment" }]
                : [],
        };
    }

    private Project Project(string id, string side, string manager, string member)
    {
        _owners[id] = side;

        return new Project
        {
            ItemId = id,
            Number = id,
            Name = id,
            AccountId = AccountOf(side),
            ManagerUserId = manager,
            Team = member is null ? [] : [new ProjectMember { UserId = member }],
            StartDate = new DateOnly(2026, 11, 16),
            CreatedUtc = CalendarTestHarness.Now,
        };
    }

    private ProjectTask ProjectTask(string id, string projectId, string side)
    {
        _owners[id] = side;

        return new ProjectTask
        {
            ItemId = id,
            ProjectId = projectId,
            Number = id,
            Title = id,
            DurationMinutes = 480,
        };
    }

    /// <summary>
    /// Gets the staff member whose plan a side's staff user manages.
    /// </summary>
    public static string PersonOf(string side)
        => "person-" + side.ToLowerInvariant();

    private Allocation Allocation(string id, string side)
    {
        _owners[id] = side;

        return new Allocation
        {
            ItemId = id,
            StaffMemberId = PersonOf(side),
            WorkItem = new RecordRef(ProjectsConstants.RecordKinds.ProjectTask, $"task-{side.ToLowerInvariant()}1"),
            StartDate = new DateOnly(2026, 11, 16),
            EndDate = new DateOnly(2026, 11, 20),
            MinutesPerDay = 240,
            Kind = AllocationKind.Hard,
            CreatedUtc = CalendarTestHarness.Now,
        };
    }

    private Agreement Agreement(string id, string side, AgreementStatus status)
    {
        _owners[id] = side;
        _owners["milestone-" + id] = side;

        return new Agreement
        {
            ItemId = id,
            Number = id,
            Name = id,
            AccountId = AccountOf(side),
            Status = status,
            StartDate = new DateOnly(2026, 1, 1),
            Milestones = [new AgreementMilestone { Id = "milestone-" + id, Name = "Delivery", Amount = 100m }],
        };
    }
}

/// <summary>
/// Whether a fixture user works for the company or is a customer.
/// </summary>
internal enum IsolationUserKind
{
    Staff,
    Portal,
}

/// <summary>
/// A user of the isolation world.
/// </summary>
/// <param name="UserId">The user id.</param>
/// <param name="Side">The account the user belongs to, <see cref="IsolationWorld.SideA"/> or <see cref="IsolationWorld.SideB"/>.</param>
/// <param name="Kind">Staff or portal.</param>
/// <param name="Principal">The signed-in user, with their permissions as claims.</param>
internal sealed record IsolationUser(string UserId, string Side, IsolationUserKind Kind, ClaimsPrincipal Principal)
{
    public override string ToString()
        => UserId;
}

/// <summary>
/// Lists the records a user gets from one way in (a list, an API, a data set, a search, a tool).
/// </summary>
internal interface IIsolationProbe
{
    /// <summary>
    /// Gets the probe's name, shown when it fails.
    /// </summary>
    string Name { get; }

    /// <summary>
    /// Lists the ids of the records the user gets.
    /// </summary>
    Task<IReadOnlyList<string>> ListAsync(IsolationWorld world, IsolationUser user, IServiceProvider services);
}
