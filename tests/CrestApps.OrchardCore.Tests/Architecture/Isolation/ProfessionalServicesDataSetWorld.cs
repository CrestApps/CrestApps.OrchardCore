using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Core.Indexes;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Expenses;
using CrestApps.OrchardCore.Expenses.Core.Indexes;
using CrestApps.OrchardCore.Expenses.Models;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Invoicing.Core.Indexes;
using CrestApps.OrchardCore.Invoicing.Migrations;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Projects;
using CrestApps.OrchardCore.Projects.Core.Indexes;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Rates;
using CrestApps.OrchardCore.Rates.Core.Indexes;
using CrestApps.OrchardCore.Rates.Models;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tickets.Changes.Indexes;
using CrestApps.OrchardCore.Tickets.Core.Indexes;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.TimeTracker;
using CrestApps.OrchardCore.TimeTracker.Core.Indexes;
using CrestApps.OrchardCore.TimeTracker.Models;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using YesSql;
using YesSql.Indexes;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.Architecture.Isolation;

/// <summary>
/// The records of the professional services data sets (WP15-T01) in the isolation world: for each account, a change, a
/// time entry and a time approval of the side's staff user, an expense report, a billable item, a rate card for the
/// account, a work role, an agreement type, an amendment and a recurring line of the account's agreement, a budget line
/// and a change order of the account's project. Every record is claimed by its side.
/// </summary>
internal static class ProfessionalServicesDataSetWorld
{
    /// <summary>
    /// Gets the index providers of the records.
    /// </summary>
    public static IIndexProvider[] IndexProviders =>
    [
        new ChangeIndexProvider(),
        new TimeTrackerIndexProvider(),
        new TimeApprovalIndexProvider(),
        new ExpenseReportIndexProvider(),
        new BillableItemReviewIndexProvider(),
        new RateCardIndexProvider(),
        new WorkRoleIndexProvider(),
        new AgreementTypeIndexProvider(),
        new AgreementAmendmentIndexProvider(),
        new ChangeOrderIndexProvider(),
    ];

    /// <summary>
    /// Gets the collections of the records.
    /// </summary>
    public static string[] Collections =>
    [
        TimeTrackerConstants.CollectionName,
        ExpensesConstants.CollectionName,
        RatesConstants.CollectionName,
    ];

    /// <summary>
    /// Creates the index tables of the records.
    /// </summary>
    public static async Task CreateSchemaAsync(ISchemaBuilder schema)
    {
        await ChangeIndexSchema.CreateAsync(schema);
        await TimeTrackerIndexSchema.CreateAsync(schema);
        await TimeApprovalIndexSchema.CreateAsync(schema);
        await ExpensesIndexSchema.CreateAsync(schema);
        await BillingReviewMigrations.CreateTablesAsync(schema);
        await RatesIndexSchema.CreateAsync(schema);
    }

    /// <summary>
    /// Adds the records of both accounts.
    /// </summary>
    public static Task SeedAsync(IsolationWorld world)
        => world.Harness.RunAsync(async services =>
        {
            var session = services.GetRequiredService<ISession>();
            var token = TestContext.Current.CancellationToken;

            foreach (var side in new[] { IsolationWorld.SideA, IsolationWorld.SideB })
            {
                var letter = side.ToLowerInvariant();
                var staffUser = "staff-" + letter;
                var account = IsolationWorld.AccountOf(side);

                // A change: the third ticket of the account's desk is a change.
                var ticket = await session.Query<ContentItem, TicketIndex>(index => index.ContentItemId == $"ticket-{letter}3").FirstOrDefaultAsync(token);
                ticket.Weld<ChangePart>();
                ticket.Alter<ChangePart>(change => change.Type = ChangeType.Normal);
                await session.SaveAsync(ticket, false, null, token);

                // Time: an entry charged to the account's agreement, and the approval of its period.
                await session.SaveAsync(Claim(world, side, new TimeEntry
                {
                    ItemId = $"time-{letter}1",
                    UserId = staffUser,
                    UserName = staffUser,
                    StageId = "stage-remote",
                    StartUtc = CalendarTestHarness.Now.AddHours(-2),
                    EndUtc = CalendarTestHarness.Now,
                    ChargedTo = new RecordRef(AgreementsConstants.RecordKind, $"agreement-{letter}1"),
                    ApprovalState = TimeEntryApprovalState.Approved,
                    CreatedUtc = CalendarTestHarness.Now,
                }), false, TimeTrackerConstants.CollectionName, token);
                await session.SaveAsync(Claim(world, side, new TimeApproval
                {
                    ItemId = $"approval-{letter}1",
                    UserId = staffUser,
                    UserName = staffUser,
                    PeriodStart = new DateOnly(2026, 10, 26),
                    PeriodEnd = new DateOnly(2026, 11, 1),
                    PeriodStartUtc = new DateTime(2026, 10, 26, 4, 0, 0, DateTimeKind.Utc),
                    PeriodEndUtc = new DateTime(2026, 11, 2, 5, 0, 0, DateTimeKind.Utc),
                    Status = TimeApprovalStatus.Approved,
                    SubmittedUtc = CalendarTestHarness.Now,
                }), false, TimeTrackerConstants.CollectionName, token);

                // An expense report of the side's staff user, with an expense for the account.
                await session.SaveAsync(Claim(world, side, new ExpenseReport
                {
                    ItemId = $"expense-report-{letter}1",
                    Number = $"expense-report-{letter}1",
                    UserId = staffUser,
                    UserName = staffUser,
                    Currency = "USD",
                    Status = ExpenseReportStatus.Approved,
                    Items = [new ExpenseItem { Id = Claim(world, side, $"expense-{letter}1"), AccountId = account }],
                    CreatedUtc = CalendarTestHarness.Now,
                }), false, ExpensesConstants.CollectionName, token);

                // A billable item of the account, waiting for billing review.
                await session.SaveAsync(Claim(world, side, new BillableItem
                {
                    ItemId = $"billable-{letter}1",
                    Party = new PartyRef(PartyKinds.Account, account),
                    Description = "Remote support",
                    Currency = "USD",
                    Quantity = 1,
                    UnitCost = 150,
                    Date = new DateOnly(2026, 11, 2),
                    AgreementId = $"agreement-{letter}1",
                    CreatedUtc = CalendarTestHarness.Now,
                }), false, InvoicingConstants.CollectionName, token);

                // A rate card for the account, a work role and an agreement type.
                await session.SaveAsync(Claim(world, side, new RateCard
                {
                    ItemId = $"rate-card-{letter}1",
                    Name = $"rate-card-{letter}1",
                    Currency = "USD",
                    ScopeKind = RatesConstants.ScopeKinds.Party,
                    Scope = new RecordRef(PartyKinds.Account, account),
                    EffectiveFrom = new DateOnly(2026, 1, 1),
                    DefaultRate = 150,
                    Status = RateCardStatus.Active,
                    CreatedUtc = CalendarTestHarness.Now,
                }), false, RatesConstants.CollectionName, token);
                await session.SaveAsync(Claim(world, side, new WorkRole { ItemId = $"work-role-{letter}1", Code = $"role-{letter}", Name = $"Role {side}" }), false, RatesConstants.CollectionName, token);
                await session.SaveAsync(Claim(world, side, new AgreementType { ItemId = $"agreement-type-{letter}1", Name = $"Type {side}", Kind = "RecurringService" }), false, AgreementsConstants.CollectionName, token);

                // An amendment and a recurring line of the account's agreement in force.
                await session.SaveAsync(Claim(world, side, new AgreementAmendment
                {
                    ItemId = $"amendment-{letter}1",
                    AgreementId = $"agreement-{letter}1",
                    AgreementNumber = $"agreement-{letter}1",
                    Sequence = 1,
                    EffectiveDate = new DateOnly(2026, 6, 1),
                    CreatedUtc = CalendarTestHarness.Now,
                }), false, AgreementsConstants.CollectionName, token);

                var agreement = await session.Query<Agreement, AgreementIndex>(index => index.ItemId == $"agreement-{letter}1", collection: AgreementsConstants.CollectionName).FirstOrDefaultAsync(token);
                agreement.Additions = [new AgreementAddition { Id = Claim(world, side, $"addition-{letter}1"), Description = "Managed services" }];
                await session.SaveAsync(agreement, false, AgreementsConstants.CollectionName, token);

                // A budget line and a change order of the project the side's staff user manages.
                var project = await session.Query<Project, ProjectIndex>(index => index.ItemId == $"project-{letter}1", collection: ProjectsConstants.CollectionName).FirstOrDefaultAsync(token);
                project.BudgetLines = [new ProjectBudgetLine { Id = Claim(world, side, $"budget-line-{letter}1"), Description = "Design", Hours = 10, Amount = 1000 }];
                await session.SaveAsync(project, false, ProjectsConstants.CollectionName, token);
                await session.SaveAsync(Claim(world, side, new ChangeOrder
                {
                    ItemId = $"change-order-{letter}1",
                    ProjectId = $"project-{letter}1",
                    Number = $"change-order-{letter}1",
                    Title = "More scope",
                    CreatedUtc = CalendarTestHarness.Now,
                }), false, ProjectsConstants.CollectionName, token);
            }
        });

    private static T Claim<T>(IsolationWorld world, string side, T record)
        where T : global::CrestApps.Core.Models.CatalogItem
    {
        world.Claim(record.ItemId, side);

        return record;
    }

    private static string Claim(IsolationWorld world, string side, string id)
    {
        world.Claim(id, side);

        return id;
    }
}
