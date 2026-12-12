using CrestApps.Core.Services;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.Tickets.Core.Services;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Portal;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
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
    /// The Agreements tab of the user's account page: the tab's permission, then its SQL list of the account's agreements.
    /// </summary>
    internal sealed class AccountAgreementsTabProbe : IIsolationProbe
    {
        public string Name => "Agreements: account tab";

        public async Task<IReadOnlyList<string>> ListAsync(IsolationWorld world, IsolationUser user, IServiceProvider services)
        {
            if (!await services.GetRequiredService<IAuthorizationService>().AuthorizeAsync(user.Principal, AgreementsPermissions.ViewAgreements))
            {
                return [];
            }

            return await AccountAgreementQuery.ListIdsAsync(services.GetRequiredService<ISession>(), IsolationWorld.AccountOf(user.Side), 25, TestContext.Current.CancellationToken);
        }
    }

    private static ICatalog<TicketDesk> Desks()
    {
        var desks = new Mock<ICatalog<TicketDesk>>();

        desks.Setup(value => value.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync([IsolationWorld.DeskA, IsolationWorld.DeskB]);
        desks.Setup(value => value.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string id, CancellationToken _) => id == IsolationWorld.DeskA.ItemId ? IsolationWorld.DeskA : id == IsolationWorld.DeskB.ItemId ? IsolationWorld.DeskB : null);

        return desks.Object;
    }
}
