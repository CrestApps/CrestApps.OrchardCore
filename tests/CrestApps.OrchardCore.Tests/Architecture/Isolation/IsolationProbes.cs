using CrestApps.Core.Services;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.Tickets.Core.Services;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Portal;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.DataSources;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.Tests.Architecture.Isolation;

/// <summary>
/// The ways in to each record family, as probes of the <see cref="IsolationWorld"/>. A new family adds its lists,
/// APIs, data sets, searches and tools here; <see cref="IsolationTests"/> runs every probe.
/// </summary>
internal static class IsolationProbes
{
    public static IEnumerable<IIsolationProbe> All()
    {
        yield return new StaffTicketListProbe();
        yield return new PortalTicketListProbe(organization: false);
        yield return new PortalTicketListProbe(organization: true);
        yield return new MyInvoicesProbe();
        yield return new AccountAgreementsTabProbe();

        // PSA lane hardening-2 (G5): agreements and invoices of the accounts a member of staff looks after (plan 16.2).
        yield return new AgreementsAdminListProbe();
        yield return new InvoicesAdminListProbe();
        yield return new InvoiceDetailProbe();
        yield return new AccountInvoicesTabProbe();
        yield return new TicketAttainmentDataSetProbe();
        yield return new PortalSharedAccountTicketsProbe();
        yield return new ProjectListProbe();
        yield return new ProjectsDataSetProbe(tasks: false);
        yield return new ProjectsDataSetProbe(tasks: true);
        yield return new AllocationListProbe();
        yield return new AllocationsDataSetProbe();
        yield return new PortalAgreementsProbe();
        yield return new PortalProjectsProbe();
        yield return new ProjectAgreementReferenceProbe();

        // WP15-T04 (PSA lane wp15a): the AI suggestion tools.
        yield return new AISuggestionTicketProbe(global::CrestApps.OrchardCore.Tickets.AI.Suggestions.TicketTriageKind.KindName);
        yield return new AISuggestionTicketProbe(global::CrestApps.OrchardCore.Tickets.AI.Suggestions.TicketSummaryKind.KindName);
        yield return new AISuggestionTicketProbe(global::CrestApps.OrchardCore.Tickets.AI.Suggestions.TicketResolutionKind.KindName);
        yield return new AISuggestionTicketProbe(global::CrestApps.OrchardCore.Tickets.AI.Suggestions.TicketDraftReplyKind.KindName);
        yield return new AISuggestionTimeProbe();
        yield return new AISuggestionReceiptProbe();
        yield return new AISuggestionTicketProbe(global::CrestApps.OrchardCore.KnowledgeBase.AI.Suggestions.KnowledgeArticleFromTicketKind.KindName);
        yield return new AISuggestionProjectPlanProbe();

        // WP15-T01 (PSA lane wp15b): the PSA data sets scoped inside an account.
        foreach (var probe in PsaDataSetProbes.Scoped())
        {
            yield return probe;
        }
    }

    /// <summary>
    /// The admin ticket list: the user's desk scopes from the access service, then the service's SQL list.
    /// </summary>
    internal sealed class StaffTicketListProbe : IIsolationProbe
    {
        public string Name => "Tickets: admin list";

        public async Task<IReadOnlyList<string>> ListAsync(IsolationWorld world, IsolationUser user, IServiceProvider services)
        {
            var access = new DefaultTicketAccessService(services.GetRequiredService<IAuthorizationService>(), Desks(), services);
            var scoped = await access.ApplyScopeAsync(user.Principal, new TicketQuery { Take = 100 }, TestContext.Current.CancellationToken);

            if (scoped is null)
            {
                return [];
            }

            var service = new DefaultTicketService(
                null, null, services.GetRequiredService<ISession>(), null, null, null, null, null, null, null, null,
                services.GetRequiredService<IClock>(), services, [], NullLogger<DefaultTicketService>.Instance, null);
            var (tickets, _) = await service.ListAsync(scoped, TestContext.Current.CancellationToken);

            return [.. tickets.Select(ticket => ticket.ContentItemId)];
        }
    }

    /// <summary>
    /// The portal's ticket list: one's own requests, or (for an account administrator) the account's.
    /// </summary>
    internal sealed class PortalTicketListProbe : IIsolationProbe
    {
        private readonly bool _organization;

        public PortalTicketListProbe(bool organization)
        {
            _organization = organization;
        }

        public string Name => _organization ? "Tickets: portal, my organization" : "Tickets: portal, my requests";

        public async Task<IReadOnlyList<string>> ListAsync(IsolationWorld world, IsolationUser user, IServiceProvider services)
        {
            if (user.Kind != IsolationUserKind.Portal)
            {
                return [];
            }

            // The portal user administers their account, as GetViewerAsync finds from the account's members.
            var viewer = new TicketPortalViewer(user.UserId, user.UserId, new PartyRef(PartyKinds.User, user.UserId), IsolationWorld.AccountOf(user.Side), null);
            var portal = new TicketPortalAccess(services.GetRequiredService<ISession>(), [], null, Desks(), services);
            var (tickets, _) = await portal.ListAsync(viewer, _organization, 0, 100, TestContext.Current.CancellationToken);

            return [.. tickets.Select(ticket => ticket.ContentItemId)];
        }
    }

    /// <summary>
    /// My Invoices: the visibility service's query of the user's billing parties, run by the invoice store.
    /// </summary>
    internal sealed class MyInvoicesProbe : IIsolationProbe
    {
        public string Name => "Invoicing: my invoices";

        public async Task<IReadOnlyList<string>> ListAsync(IsolationWorld world, IsolationUser user, IServiceProvider services)
        {
            var membership = new Mock<IPartyMembershipService>();

            membership.Setup(value => value.GetPartiesAsync(It.IsAny<string>(), It.IsAny<PartyAccess>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((string userId, PartyAccess _, CancellationToken _) => userId == user.UserId && user.Kind == IsolationUserKind.Portal
                    ? [new PartyRef(PartyKinds.Account, IsolationWorld.AccountOf(user.Side))]
                    : []);

            var query = await new DefaultInvoiceVisibilityService(membership.Object).CreateQueryAsync(user.UserId, TestContext.Current.CancellationToken);
            var store = new InvoiceStore(services.GetRequiredService<ISession>(), services.GetRequiredService<IClock>());
            var page = await store.PageAsync(1, 100, query, TestContext.Current.CancellationToken);

            return [.. page.Entries.Select(invoice => invoice.ItemId)];
        }
    }

    /// <summary>
    /// The Agreements section of the client portal (WP14-T04): the agreements of the accounts the portal user is a member
    /// of, never a draft.
    /// </summary>
    internal sealed class PortalAgreementsProbe : IIsolationProbe
    {
        public string Name => "Agreements: portal";

        public async Task<IReadOnlyList<string>> ListAsync(IsolationWorld world, IsolationUser user, IServiceProvider services)
        {
            var portal = new AgreementPortalService(
                services.GetRequiredService<ISession>(),
                Mock.Of<global::CrestApps.OrchardCore.Agreements.Services.IAgreementManager>(),
                Mock.Of<global::CrestApps.OrchardCore.Agreements.Services.IAgreementBalanceService>(),
                PortalMembership(user));

            return [.. (await portal.ListAsync(user.UserId, TestContext.Current.CancellationToken)).Select(agreement => agreement.Id)];
        }
    }

    /// <summary>
    /// The Projects section of the client portal (WP14-T04): the projects of the accounts the portal user is a member of.
    /// </summary>
    internal sealed class PortalProjectsProbe : IIsolationProbe
    {
        public string Name => "Projects: portal";

        public async Task<IReadOnlyList<string>> ListAsync(IsolationWorld world, IsolationUser user, IServiceProvider services)
        {
            var portal = new global::CrestApps.OrchardCore.Projects.Core.Services.ProjectPortalService(
                services.GetRequiredService<ISession>(),
                Mock.Of<global::CrestApps.OrchardCore.Projects.Services.IProjectService>(),
                Mock.Of<global::CrestApps.OrchardCore.Projects.Services.IProjectTaskService>(),
                Mock.Of<global::CrestApps.OrchardCore.Projects.Services.IChangeOrderService>(),
                PortalMembership(user),
                new global::CrestApps.OrchardCore.Tests.AccountingSync.PassThroughStringLocalizer<global::CrestApps.OrchardCore.Projects.Core.Services.ProjectPortalService>());

            return [.. (await portal.ListAsync(user.UserId, TestContext.Current.CancellationToken)).Select(project => project.Id)];
        }
    }

    // A portal user is a member of their side's account; staff are members of none.
    private static IPartyMembershipService PortalMembership(IsolationUser user)
    {
        var membership = new Mock<IPartyMembershipService>();
        IReadOnlyList<PartyRef> Parties(string userId)
            => userId == user.UserId && user.Kind == IsolationUserKind.Portal ? [new PartyRef(PartyKinds.Account, IsolationWorld.AccountOf(user.Side))] : [];

        membership.Setup(value => value.GetPartiesAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string userId, CancellationToken _) => Parties(userId));
        membership.Setup(value => value.GetPartiesAsync(It.IsAny<string>(), It.IsAny<PartyAccess>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string userId, PartyAccess _, CancellationToken _) => Parties(userId));

        return membership.Object;
    }

    /// <summary>
    /// The Agreements tab of every account's page, as the tab's driver shows it: only on the page of an account whose
    /// agreements the agreement access service lets the user see (plan 16.2), then its SQL list of the account's
    /// agreements.
    /// </summary>
    internal sealed class AccountAgreementsTabProbe : IIsolationProbe
    {
        public string Name => "Agreements: account tab";

        public async Task<IReadOnlyList<string>> ListAsync(IsolationWorld world, IsolationUser user, IServiceProvider services)
        {
            var scope = await AgreementAccess(services).GetScopeAsync(user.Principal, TestContext.Current.CancellationToken);
            var ids = new List<string>();

            foreach (var accountId in new[] { IsolationWorld.AccountA, IsolationWorld.AccountB })
            {
                if (scope?.Includes(accountId) == true)
                {
                    ids.AddRange(await AccountAgreementQuery.ListIdsAsync(services.GetRequiredService<ISession>(), accountId, 25, TestContext.Current.CancellationToken));
                }
            }

            return ids;
        }
    }

    /// <summary>
    /// The admin list of agreements (PSA lane hardening-2): the scope of the agreement access service, as the list's query
    /// context, run by the agreement store.
    /// </summary>
    internal sealed class AgreementsAdminListProbe : IIsolationProbe
    {
        public string Name => "Agreements: admin list";

        public async Task<IReadOnlyList<string>> ListAsync(IsolationWorld world, IsolationUser user, IServiceProvider services)
        {
            if (await AgreementAccess(services).GetScopeAsync(user.Principal, TestContext.Current.CancellationToken) is not { } scope)
            {
                return [];
            }

            var page = await new AgreementStore(services.GetRequiredService<ISession>()).PageAsync(1, 100, new AgreementListQueryContext
            {
                AccountIds = scope.All ? null : scope.AccountIds,
            });

            return [.. page.Entries.Select(agreement => agreement.ItemId)];
        }
    }

    /// <summary>
    /// The admin list of invoices (PSA lane hardening-2): the scope of the invoice access service, as the bill-to parties
    /// of the list's query, run by the invoice store.
    /// </summary>
    internal sealed class InvoicesAdminListProbe : IIsolationProbe
    {
        public string Name => "Invoicing: admin invoice list";

        public async Task<IReadOnlyList<string>> ListAsync(IsolationWorld world, IsolationUser user, IServiceProvider services)
        {
            if (await InvoiceAccess(services).GetScopeAsync(user.Principal, TestContext.Current.CancellationToken) is not { } scope)
            {
                return [];
            }

            var billTo = scope.BillToParties();
            var store = new InvoiceStore(services.GetRequiredService<ISession>(), services.GetRequiredService<IClock>());
            var page = await store.PageAsync(1, 100, new global::CrestApps.OrchardCore.Invoicing.Services.InvoiceQuery { BillTo = billTo ?? [], OnlyBillTo = billTo is not null }, TestContext.Current.CancellationToken);

            return [.. page.Entries.Select(invoice => invoice.ItemId)];
        }
    }

    /// <summary>
    /// An admin invoice page opened by its id (PSA lane hardening-2): every invoice of both accounts, kept only when the
    /// invoice access service's scope holds it, as the Detail, Document and PDF actions check.
    /// </summary>
    internal sealed class InvoiceDetailProbe : IIsolationProbe
    {
        public string Name => "Invoicing: admin invoice page by id";

        public async Task<IReadOnlyList<string>> ListAsync(IsolationWorld world, IsolationUser user, IServiceProvider services)
        {
            var scope = await InvoiceAccess(services).GetScopeAsync(user.Principal, TestContext.Current.CancellationToken);
            var store = new InvoiceStore(services.GetRequiredService<ISession>(), services.GetRequiredService<IClock>());
            var ids = new List<string>();

            foreach (var id in new[] { "invoice-a1", "invoice-a2", "invoice-b1", "invoice-b2" })
            {
                if (scope.Includes(await store.FindByIdAsync(id, TestContext.Current.CancellationToken)))
                {
                    ids.Add(id);
                }
            }

            return ids;
        }
    }

    /// <summary>
    /// The Invoices section of every account's page (PSA lane hardening-2), as its driver shows it: only on the page of
    /// an account whose invoices the invoice access service lets the user see, then the account's invoices.
    /// </summary>
    internal sealed class AccountInvoicesTabProbe : IIsolationProbe
    {
        public string Name => "Invoicing: account invoices section";

        public async Task<IReadOnlyList<string>> ListAsync(IsolationWorld world, IsolationUser user, IServiceProvider services)
        {
            var scope = await InvoiceAccess(services).GetScopeAsync(user.Principal, TestContext.Current.CancellationToken);
            var store = new InvoiceStore(services.GetRequiredService<ISession>(), services.GetRequiredService<IClock>());
            var ids = new List<string>();

            foreach (var accountId in new[] { IsolationWorld.AccountA, IsolationWorld.AccountB })
            {
                if (scope?.Includes(accountId) == true)
                {
                    var page = await store.PageAsync(1, 100, new global::CrestApps.OrchardCore.Invoicing.Services.InvoiceQuery { BillTo = [new PartyRef(PartyKinds.Account, accountId)], OnlyBillTo = true }, TestContext.Current.CancellationToken);

                    ids.AddRange(page.Entries.Select(invoice => invoice.ItemId));
                }
            }

            return ids;
        }
    }

    // The production access services, with the accounts each member of staff looks after.
    internal static AgreementAccessService AgreementAccess(IServiceProvider services)
        => new(services.GetRequiredService<IAuthorizationService>(), [IsolationWorld.AccountScopes()]);

    internal static InvoiceAccessService InvoiceAccess(IServiceProvider services)
        => new(services.GetRequiredService<IAuthorizationService>(), [IsolationWorld.AccountScopes()]);

    /// <summary>
    /// The PSA portal's shared account requests (WP04-T07): a plain member of an account that shares its requests with
    /// its members, through the Tickets Portal's list of the account's requests.
    /// </summary>
    internal sealed class PortalSharedAccountTicketsProbe : IIsolationProbe
    {
        public string Name => "PSA portal: an account's requests shared with a member";

        public async Task<IReadOnlyList<string>> ListAsync(IsolationWorld world, IsolationUser user, IServiceProvider services)
        {
            if (user.Kind != IsolationUserKind.Portal)
            {
                return [];
            }

            var viewer = new TicketPortalViewer(user.UserId, user.UserId, new PartyRef(PartyKinds.User, user.UserId), null, null)
            {
                MemberAccountId = IsolationWorld.AccountOf(user.Side),
                SharedAccountId = IsolationWorld.AccountOf(user.Side),
            };
            var portal = new TicketPortalAccess(services.GetRequiredService<ISession>(), [], null, Desks(), services);
            var (tickets, _) = await portal.ListAsync(viewer, organization: true, 0, 100, TestContext.Current.CancellationToken);

            return [.. tickets.Select(ticket => ticket.ContentItemId)];
        }
    }

    /// <summary>
    /// The ticket service level attainment data set (WP04-T05): the reader's ticket scope, then the rows of the tickets in
    /// it.
    /// </summary>
    internal sealed class TicketAttainmentDataSetProbe : IIsolationProbe
    {
        public string Name => "Tickets: service level attainment data set";

        public async Task<IReadOnlyList<string>> ListAsync(IsolationWorld world, IsolationUser user, IServiceProvider services)
        {
            var session = services.GetRequiredService<ISession>();
            var authorization = services.GetRequiredService<IAuthorizationService>();
            var definitions = new Mock<global::OrchardCore.ContentManagement.Metadata.IContentDefinitionManager>();
            definitions.Setup(value => value.ListTypeDefinitionsAsync()).ReturnsAsync([]);
            var access = new global::CrestApps.OrchardCore.Tickets.Reports.DataSources.TicketReportAccess(
                new DefaultTicketAccessService(authorization, Desks(), services),
                session,
                Desks(),
                Empty<TicketStatus>(),
                Empty<TicketPriority>(),
                Mock.Of<global::CrestApps.OrchardCore.Tickets.Services.ITicketCategoryService>(),
                definitions.Object);
            var dataSet = new global::CrestApps.OrchardCore.Tickets.Reports.DataSources.TicketServiceLevelAttainmentReportDataSet(session, authorization, access, services, global::CrestApps.OrchardCore.Tests.Doubles.RecipeRoundTrip.Localizer<global::CrestApps.OrchardCore.Tickets.Reports.DataSources.TicketServiceLevelAttainmentReportDataSet>());
            var table = await new ProbeDataSource(dataSet).ReadRowsAsync(new global::OrchardCore.DataSources.DataSourceQuery
            {
                DataSet = global::CrestApps.OrchardCore.Tickets.Reports.DataSources.TicketServiceLevelAttainmentReportDataSet.DataSetName,
                Fields = new HashSet<string>(StringComparer.Ordinal),
                MaxRows = 100,
                Context = new global::OrchardCore.DataSources.DataSourceContext { User = user.Principal },
            }, 100, TestContext.Current.CancellationToken);
            var ticketField = table.Fields.Select((field, index) => (field.Name, index)).FirstOrDefault(field => field.Name == global::CrestApps.OrchardCore.Tickets.Reports.DataSources.TicketReportDataSets.TicketIdField, (null, -1)).index;

            if (ticketField < 0)
            {
                return [];
            }

            return [.. table.Rows.Select(row => row[ticketField]?.ToString()).Distinct(StringComparer.Ordinal)];
        }
    }

    /// <summary>
    /// The project list (WP09): the user's project scope from the access service, then the store's SQL list.
    /// </summary>
    internal sealed class ProjectListProbe : IIsolationProbe
    {
        public string Name => "Projects: admin list";

        public async Task<IReadOnlyList<string>> ListAsync(IsolationWorld world, IsolationUser user, IServiceProvider services)
        {
            var store = new global::CrestApps.OrchardCore.Projects.Core.Services.ProjectStore(services.GetRequiredService<ISession>());
            var access = new global::CrestApps.OrchardCore.Projects.Core.Services.DefaultProjectAccessService(services.GetRequiredService<IAuthorizationService>(), store);

            if (await access.GetScopeAsync(user.Principal, TestContext.Current.CancellationToken) is not { } scope)
            {
                return [];
            }

            var (projects, _) = await store.ListAsync(scope, new global::CrestApps.OrchardCore.Projects.Models.ProjectListQuery { Take = 100 }, TestContext.Current.CancellationToken);

            return [.. projects.Select(project => project.ItemId)];
        }
    }

    /// <summary>
    /// The Projects data source's project and task data sets (WP09): the reader's project scope, then the rows.
    /// </summary>
    internal sealed class ProjectsDataSetProbe : IIsolationProbe
    {
        private readonly bool _tasks;

        public ProjectsDataSetProbe(bool tasks)
        {
            _tasks = tasks;
        }

        public string Name => _tasks ? "Projects: tasks data set" : "Projects: projects data set";

        public async Task<IReadOnlyList<string>> ListAsync(IsolationWorld world, IsolationUser user, IServiceProvider services)
        {
            var session = services.GetRequiredService<ISession>();
            var authorization = services.GetRequiredService<IAuthorizationService>();
            var access = new global::CrestApps.OrchardCore.Projects.Core.Services.DefaultProjectAccessService(authorization, new global::CrestApps.OrchardCore.Projects.Core.Services.ProjectStore(session));
            global::OrchardCore.DataSources.IRecordDataSet dataSet = _tasks
                ? new global::CrestApps.OrchardCore.Projects.Reports.ProjectTasksDataSet(session, authorization, access, global::CrestApps.OrchardCore.Tests.Doubles.RecipeRoundTrip.Localizer<global::CrestApps.OrchardCore.Projects.Reports.ProjectTasksDataSet>())
                : new global::CrestApps.OrchardCore.Projects.Reports.ProjectsDataSet(session, authorization, access, global::CrestApps.OrchardCore.Tests.Doubles.RecipeRoundTrip.Localizer<global::CrestApps.OrchardCore.Projects.Reports.ProjectsDataSet>());
            var idField = _tasks ? global::CrestApps.OrchardCore.Projects.Reports.ProjectTasksDataSet.TaskIdField : global::CrestApps.OrchardCore.Projects.Reports.ProjectsDataSet.ProjectIdField;
            var table = await new ProbeDataSource(dataSet).ReadRowsAsync(new global::OrchardCore.DataSources.DataSourceQuery
            {
                DataSet = _tasks ? global::CrestApps.OrchardCore.Projects.Reports.ProjectTasksDataSet.DataSetName : global::CrestApps.OrchardCore.Projects.Reports.ProjectsDataSet.DataSetName,
                Fields = new HashSet<string>(StringComparer.Ordinal),
                MaxRows = 100,
                Context = new global::OrchardCore.DataSources.DataSourceContext { User = user.Principal },
            }, 100, TestContext.Current.CancellationToken);
            var index = table.Fields.Select((field, position) => (field.Name, position)).FirstOrDefault(field => field.Name == idField, (null, -1)).position;

            return index < 0 ? [] : [.. table.Rows.Select(row => row[index]?.ToString()).Distinct(StringComparer.Ordinal)];
        }
    }

    // Reads one data set as a data source does.
    private sealed class ProbeDataSource : global::OrchardCore.DataSources.RecordDataSource, global::OrchardCore.DataSources.IDataSource
    {
        private readonly global::OrchardCore.DataSources.IRecordDataSet[] _dataSets;

        public ProbeDataSource(params global::OrchardCore.DataSources.IRecordDataSet[] dataSets)
        {
            _dataSets = dataSets;
        }

        public static string Name => "IsolationProbe";

        public static global::OrchardCore.Localization.LocalizationSource DisplayName { get; } = global::OrchardCore.Localization.LocalizationSource.Create<ProbeDataSource>("Isolation probe");

        public static global::OrchardCore.Localization.LocalizationSource Description { get; } = global::OrchardCore.Localization.LocalizationSource.Create<ProbeDataSource>("Isolation probe");

        protected override IEnumerable<global::OrchardCore.DataSources.IRecordDataSet> DataSets => _dataSets;
    }

    private static ICatalog<T> Empty<T>()
        where T : global::CrestApps.Core.Models.CatalogItem
    {
        var catalog = new Mock<ICatalog<T>>();
        catalog.Setup(value => value.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync([]);

        return catalog.Object;
    }

    private static ICatalog<TicketDesk> Desks()
    {
        var desks = new Mock<ICatalog<TicketDesk>>();

        desks.Setup(value => value.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync([IsolationWorld.DeskA, IsolationWorld.DeskB]);
        desks.Setup(value => value.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string id, CancellationToken _) => id == IsolationWorld.DeskA.ItemId ? IsolationWorld.DeskA : id == IsolationWorld.DeskB.ItemId ? IsolationWorld.DeskB : null);

        return desks.Object;
    }

    /// <summary>
    /// The allocations list (WP10): the reader's resource plan scope from their Staff scope, then the store's list.
    /// </summary>
    internal sealed class AllocationListProbe : IIsolationProbe
    {
        public string Name => "Resource planning: allocations list";

        public async Task<IReadOnlyList<string>> ListAsync(IsolationWorld world, IsolationUser user, IServiceProvider services)
        {
            if (await ResourcePlanningAccess(services).GetScopeAsync(user.Principal, TestContext.Current.CancellationToken) is not { } scope)
            {
                return [];
            }

            var store = new global::CrestApps.OrchardCore.ResourcePlanning.Core.Services.AllocationStore(services.GetRequiredService<ISession>());
            var (allocations, _) = await store.ListAsync(scope, new global::CrestApps.OrchardCore.ResourcePlanning.Core.Services.AllocationListQuery { Take = 100 }, TestContext.Current.CancellationToken);

            return [.. allocations.Select(allocation => allocation.ItemId)];
        }
    }

    /// <summary>
    /// The Resource Planning data source's allocations data set (WP10): the reader's resource plan scope, then the rows.
    /// </summary>
    internal sealed class AllocationsDataSetProbe : IIsolationProbe
    {
        public string Name => "Resource planning: allocations data set";

        public async Task<IReadOnlyList<string>> ListAsync(IsolationWorld world, IsolationUser user, IServiceProvider services)
        {
            global::OrchardCore.DataSources.IRecordDataSet dataSet = new global::CrestApps.OrchardCore.ResourcePlanning.Reports.AllocationsDataSet(
                services.GetRequiredService<ISession>(),
                services.GetRequiredService<IAuthorizationService>(),
                ResourcePlanningAccess(services),
                global::CrestApps.OrchardCore.Tests.Doubles.RecipeRoundTrip.Localizer<global::CrestApps.OrchardCore.ResourcePlanning.Reports.AllocationsDataSet>());
            var table = await new ProbeDataSource(dataSet).ReadRowsAsync(new global::OrchardCore.DataSources.DataSourceQuery
            {
                DataSet = global::CrestApps.OrchardCore.ResourcePlanning.Reports.AllocationsDataSet.DataSetName,
                Fields = new HashSet<string>(StringComparer.Ordinal),
                MaxRows = 100,
                Context = new global::OrchardCore.DataSources.DataSourceContext { User = user.Principal },
            }, 100, TestContext.Current.CancellationToken);
            var index = table.Fields.Select((field, position) => (field.Name, position)).FirstOrDefault(field => field.Name == "AllocationId", (null, -1)).position;

            return index < 0 ? [] : [.. table.Rows.Select(row => row[index]?.ToString()).Distinct(StringComparer.Ordinal)];
        }
    }

    // The production access rule, with a Staff scope in which each side's staff user manages that side's person.
    private static global::CrestApps.OrchardCore.ResourcePlanning.Core.Services.DefaultResourcePlanningAccessService ResourcePlanningAccess(IServiceProvider services)
    {
        var staffScope = new Mock<global::CrestApps.OrchardCore.Staff.Services.IStaffScopeService>();

        staffScope.Setup(scope => scope.GetScopeAsync(It.IsAny<System.Security.Claims.ClaimsPrincipal>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((System.Security.Claims.ClaimsPrincipal principal, CancellationToken _) =>
            {
                var userId = principal?.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;

                return userId is "staff-a" or "staff-b"
                    ? new global::CrestApps.OrchardCore.Staff.Services.StaffScope(false, new HashSet<string>(), new HashSet<string> { IsolationWorld.PersonOf(userId == "staff-a" ? IsolationWorld.SideA : IsolationWorld.SideB) })
                    : global::CrestApps.OrchardCore.Staff.Services.StaffScope.None;
            });

        return new global::CrestApps.OrchardCore.ResourcePlanning.Core.Services.DefaultResourcePlanningAccessService(
            services.GetRequiredService<IAuthorizationService>(),
            staffScope.Object,
            Mock.Of<global::CrestApps.OrchardCore.Staff.Services.IStaffMemberManager>(),
            services.GetRequiredService<IClock>());
    }
}