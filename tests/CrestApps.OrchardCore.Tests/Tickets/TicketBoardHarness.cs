using System.Reflection;
using System.Security.Claims;
using System.Text.Json.Nodes;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Teams.Models;
using CrestApps.OrchardCore.Teams.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tickets.Core.Services;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Recipes;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.Security;
using OrchardCore.Security.Permissions;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Tests.Tickets;

/// <summary>
/// Ticket boards as an agent and a board owner see them, behind a seam that does not name the classes that implement
/// them: boards are written and read as <see cref="BoardSpec"/>, columns as <see cref="ColumnView"/> and moves as
/// <see cref="MoveView"/>. The characterization tests (<see cref="TicketBoardCharacterizationTests"/>) only talk to this
/// harness, so they keep pinning the same behaviour when the boards move to another building block: only the adapter
/// at the bottom of this file changes.
/// </summary>
internal sealed class TicketBoardHarness : IAsyncDisposable
{
    /// <summary>
    /// A status the kit has no copy of: on hold with a supplier.
    /// </summary>
    public static readonly TicketStatus OnHold = new() { ItemId = "onhold", Name = "With a supplier", Category = TicketStatusCategory.OnHold, Order = 40 };

    private readonly TicketKit _kit;

    private TicketBoardHarness(TicketKit kit, ScopeRecorder access, List<TicketUpdate> updates)
    {
        _kit = kit;
        Access = access;
        Updates = updates;
    }

    /// <summary>
    /// Gets the ticket access the boards go through: what the agent may do, and every query it scoped.
    /// </summary>
    public ScopeRecorder Access { get; }

    /// <summary>
    /// Gets every change asked of the ticket service's <see cref="ITicketService.UpdateAsync"/>, in order.
    /// </summary>
    public List<TicketUpdate> Updates { get; }

    /// <summary>
    /// Creates the harness: the kit's statuses plus <see cref="OnHold"/>, the support desk, Ana in the IT team.
    /// </summary>
    /// <returns>The harness.</returns>
    public static async Task<TicketBoardHarness> CreateAsync()
    {
        var access = new ScopeRecorder();
        var updates = new List<TicketUpdate>();
        var kit = await TicketKit.CreateAsync(configureServices: services =>
        {
            var statuses = new[] { TicketKit.New, TicketKit.Open, TicketKit.Pending, OnHold, TicketKit.Solved, TicketKit.Closed };
            var catalog = new Mock<ICatalog<TicketStatus>>();
            catalog.Setup(value => value.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync(statuses);
            catalog.Setup(value => value.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((string id, CancellationToken _) => statuses.FirstOrDefault(status => status.ItemId == id));

            var memberships = new Mock<ITeamMembershipService>();
            memberships.Setup(service => service.GetMembershipsAsync("ana", It.IsAny<DateOnly?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync([new TeamMember { TeamId = "it-team", UserId = "ana" }]);

            services.AddSingleton(catalog.Object);
            services.AddSingleton<ITicketAccessService>(access);
            services.AddSingleton(memberships.Object);
            services.AddSingleton<IAuthorizationService>(new PermissionClaimsAuthorizationService());
            services.AddSingleton(Users());

            // Every UpdateAsync is recorded on its way to the real ticket service.
            services.AddScoped<DefaultTicketService>();
            services.AddScoped(provider => UpdateRecorder.Wrap(provider.GetRequiredService<DefaultTicketService>(), updates));

            AddBoards(services);
        });

        return new TicketBoardHarness(kit, access, updates);
    }

    /// <summary>
    /// Creates a ticket on the support desk, in the status New.
    /// </summary>
    /// <param name="subject">The subject.</param>
    /// <returns>The ticket's id.</returns>
    public async Task<string> CreateTicketAsync(string subject = "Printer jams")
        => (await _kit.CreateAsync(subject)).Ticket.ContentItemId;

    /// <summary>
    /// Sets a ticket's status through the ticket service, as the ticket page does.
    /// </summary>
    /// <param name="ticketId">The ticket.</param>
    /// <param name="statusId">The status.</param>
    /// <returns>A task.</returns>
    public Task SetStatusAsync(string ticketId, string statusId)
        => _kit.RunAsync(services => services.GetRequiredService<DefaultTicketService>().UpdateAsync(ticketId, new TicketUpdate { StatusId = statusId }, cancellationToken: TestContext.Current.CancellationToken));

    /// <summary>
    /// Gets a ticket's status now.
    /// </summary>
    /// <param name="ticketId">The ticket.</param>
    /// <returns>The status.</returns>
    public async Task<string> StatusOfAsync(string ticketId)
        => (await _kit.GetAsync(ticketId)).GetOrCreate<TicketPart>().StatusId;

    /// <summary>
    /// Gets the bodies of a ticket's timeline entries.
    /// </summary>
    /// <param name="ticketId">The ticket.</param>
    /// <returns>The bodies.</returns>
    public async Task<IReadOnlyList<string>> TimelineAsync(string ticketId)
        => [.. (await _kit.EntriesAsync(ticketId)).Select(entry => entry.Body ?? string.Empty)];

    /// <summary>
    /// Returns a signed-in user with the permissions given.
    /// </summary>
    /// <param name="userId">The user's id, which is also their name.</param>
    /// <param name="permissions">The permissions they hold.</param>
    /// <returns>The user.</returns>
    public static ClaimsPrincipal User(string userId, params Permission[] permissions)
        => new(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, userId), new Claim(ClaimTypes.Name, userId), .. permissions.Select(permission => new Claim(Permission.ClaimType, permission.Name))],
            "test"));

    /// <inheritdoc/>
    public ValueTask DisposeAsync()
        => _kit.DisposeAsync();

    // Ana and Ben are users of this site, with the ids ana and ben.
    private static UserManager<IUser> Users()
    {
        var users = new Mock<UserManager<IUser>>(Mock.Of<IUserStore<IUser>>(), null, null, null, null, null, null, null, null);

        foreach (var name in new[] { "ana", "ben" })
        {
            var user = Mock.Of<IUser>(value => value.UserName == name);
            users.Setup(manager => manager.FindByNameAsync(name)).ReturnsAsync(user);
            users.Setup(manager => manager.FindByIdAsync(name)).ReturnsAsync(user);
            users.Setup(manager => manager.GetUserIdAsync(user)).ReturnsAsync(name);
            users.Setup(manager => manager.GetUserNameAsync(user)).ReturnsAsync(name);
        }

        return users.Object;
    }

    /// <summary>
    /// A board as the tests write and read it.
    /// </summary>
    internal sealed record BoardSpec
    {
        public string Id { get; init; }

        public string Name { get; init; }

        public string OwnerId { get; init; }

        public string TeamId { get; init; }

        public int Order { get; init; }

        public IReadOnlyList<string> DeskIds { get; init; } = [];

        public IReadOnlyList<ColumnSpec> Columns { get; init; } = [];
    }

    /// <summary>
    /// A column of a board as the tests write and read it.
    /// </summary>
    internal sealed record ColumnSpec(string Id, string Name, IReadOnlyList<string> StatusIds, string DefaultStatusId = null, int? Limit = null);

    /// <summary>
    /// A column of a board as a viewer sees it.
    /// </summary>
    internal sealed record ColumnView(string Id, IReadOnlyList<string> StatusIds, IReadOnlyList<string> Subjects, int Total, int? Limit);

    /// <summary>
    /// What a move on a board did.
    /// </summary>
    internal sealed record MoveView(bool Succeeded, bool Changed, bool Stale, IReadOnlyList<string> Choices, IReadOnlyList<string> Errors)
    {
        public bool NeedsChoice => Choices.Count > 0;
    }

    /// <summary>
    /// The ticket access the boards go through: the agent sees and changes the support desk's tickets, and every query
    /// scoped is recorded.
    /// </summary>
    internal sealed class ScopeRecorder : ITicketAccessService
    {
        public HashSet<TicketOperation> Allowed { get; } = [TicketOperation.ViewAll, TicketOperation.ViewTeam, TicketOperation.ViewAssigned, TicketOperation.Edit];

        public bool SeesNoDesk { get; set; }

        public List<TicketQuery> Scoped { get; } = [];

        public Task<bool> CanAsync(ClaimsPrincipal user, ContentItem ticket, TicketOperation operation, CancellationToken cancellationToken = default)
            => Task.FromResult(!SeesNoDesk && Allowed.Contains(operation));

        public Task<IReadOnlyDictionary<string, TicketViewScope>> GetViewScopesAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyDictionary<string, TicketViewScope>>(SeesNoDesk ? new Dictionary<string, TicketViewScope>() : new Dictionary<string, TicketViewScope> { ["support"] = TicketViewScope.All });

        public Task<TicketScopedQuery> ApplyScopeAsync(ClaimsPrincipal user, TicketQuery query, CancellationToken cancellationToken = default)
        {
            lock (Scoped)
            {
                Scoped.Add(query);
            }

            return Task.FromResult(SeesNoDesk ? null : new TicketScopedQuery { Query = query, AllDeskIds = ["support"], UserId = "agent" });
        }

        public Task<bool> CanBeAssignedAsync(string userId, string deskId, CancellationToken cancellationToken = default)
            => Task.FromResult(true);
    }

    /// <summary>
    /// Grants a permission held as a claim, or implied by one held, as Orchard Core's role handler does.
    /// </summary>
    internal sealed class PermissionClaimsAuthorizationService : IAuthorizationService
    {
        public Task<AuthorizationResult> AuthorizeAsync(ClaimsPrincipal user, object resource, IEnumerable<IAuthorizationRequirement> requirements)
            => Task.FromResult(requirements.OfType<PermissionRequirement>().All(requirement => Holds(user, requirement.Permission))
                ? AuthorizationResult.Success()
                : AuthorizationResult.Failed());

        public Task<AuthorizationResult> AuthorizeAsync(ClaimsPrincipal user, object resource, string policyName)
            => Task.FromResult(AuthorizationResult.Failed());

        private static bool Holds(ClaimsPrincipal user, Permission permission)
            => user.HasClaim(Permission.ClaimType, permission.Name) || (permission.ImpliedBy?.Any(implied => Holds(user, implied)) ?? false);
    }

    /// <summary>
    /// Records every <see cref="ITicketService.UpdateAsync"/> and hands each call to the real ticket service.
    /// </summary>
    internal class UpdateRecorder : DispatchProxy
    {
        private ITicketService _inner;
        private List<TicketUpdate> _updates;

        public static ITicketService Wrap(ITicketService inner, List<TicketUpdate> updates)
        {
            var proxy = Create<ITicketService, UpdateRecorder>();
            var recorder = (UpdateRecorder)(object)proxy;
            recorder._inner = inner;
            recorder._updates = updates;

            return proxy;
        }

        protected override object Invoke(MethodInfo targetMethod, object[] args)
        {
            if (targetMethod.Name == nameof(ITicketService.UpdateAsync) && args?.Length > 1 && args[1] is TicketUpdate update)
            {
                lock (_updates)
                {
                    _updates.Add(update);
                }
            }

            try
            {
                return targetMethod.Invoke(_inner, args);
            }
            catch (TargetInvocationException exception) when (exception.InnerException is not null)
            {
                throw exception.InnerException;
            }
        }
    }

    // ------------------------------------------------------------------------------------------------------------
    // The adapter: how today's ticket boards are reached. This is the only part that changes when the boards move.
    // The ticket boards are boards of the Boards building block, whose source is tickets (TicketBoardSource).
    // ------------------------------------------------------------------------------------------------------------

    private static void AddBoards(IServiceCollection services)
    {
        services.AddSingleton<InMemoryCatalog<global::CrestApps.OrchardCore.Boards.Models.Board>>();
        services.AddSingleton<ICatalog<global::CrestApps.OrchardCore.Boards.Models.Board>>(provider => provider.GetRequiredService<InMemoryCatalog<global::CrestApps.OrchardCore.Boards.Models.Board>>());
        services.AddScoped<ICatalogEntryHandler<global::CrestApps.OrchardCore.Boards.Models.Board>, global::CrestApps.OrchardCore.Boards.Core.Handlers.BoardHandler>();
        services.AddScoped<global::OrchardCore.Recipes.Services.IRecipeStepHandler, global::CrestApps.OrchardCore.Boards.Recipes.BoardsRecipeStep>();
        services.AddScoped<global::CrestApps.OrchardCore.Boards.Services.IBoardService, global::CrestApps.OrchardCore.Boards.Core.Services.DefaultBoardService>();
        services.AddLazy<IEnumerable<global::CrestApps.OrchardCore.Boards.Services.IBoardObserver>>();
        services.AddScoped<global::CrestApps.OrchardCore.Tickets.Boards.TicketBoardCards>();
        services.AddBoardSource<global::CrestApps.OrchardCore.Tickets.Boards.TicketBoardSource>(global::CrestApps.OrchardCore.Tickets.Boards.TicketBoardSource.SourceKind);

        // What the cards show around the ticket (local times, links) is not what these tests pin.
        services.AddSingleton(Mock.Of<global::OrchardCore.Modules.ILocalClock>());
        services.AddSingleton(Mock.Of<Microsoft.AspNetCore.Routing.LinkGenerator>());
        services.AddSingleton<Microsoft.AspNetCore.Http.IHttpContextAccessor>(new Microsoft.AspNetCore.Http.HttpContextAccessor());
    }

    /// <summary>
    /// Keeps a board, as it would be saved.
    /// </summary>
    /// <param name="spec">The board.</param>
    /// <returns>A task.</returns>
    public Task AddBoardAsync(BoardSpec spec)
        => _kit.RunAsync(async services =>
        {
            await services.GetRequiredService<InMemoryCatalog<global::CrestApps.OrchardCore.Boards.Models.Board>>().CreateAsync(new global::CrestApps.OrchardCore.Boards.Models.Board
            {
                ItemId = spec.Id,
                Name = spec.Name,
                Source = global::CrestApps.OrchardCore.Tickets.Boards.TicketBoardSource.SourceKind,
                OwnerId = spec.OwnerId,
                SharedWithTeamId = spec.TeamId,
                Order = spec.Order,
                Filter = global::CrestApps.OrchardCore.Tickets.Boards.TicketBoardSource.FilterOf(new TicketQuery { DeskIds = [.. spec.DeskIds] }),
                Columns = [.. spec.Columns.Select(column => new global::CrestApps.OrchardCore.Boards.Models.BoardColumn
                {
                    Id = column.Id,
                    Name = column.Name,
                    StatusIds = [.. column.StatusIds],
                    DefaultStatusId = column.DefaultStatusId,
                    Limit = column.Limit,
                })],
            }, TestContext.Current.CancellationToken);

            return true;
        });

    /// <summary>
    /// Reads a board back.
    /// </summary>
    /// <param name="boardId">The board.</param>
    /// <returns>The board, or <see langword="null"/>.</returns>
    public Task<BoardSpec> FindBoardAsync(string boardId)
        => _kit.ReadAsync(async services => await services.GetRequiredService<ICatalog<global::CrestApps.OrchardCore.Boards.Models.Board>>().FindByIdAsync(boardId, TestContext.Current.CancellationToken) is { } board
            ? new BoardSpec
            {
                Id = board.ItemId,
                Name = board.Name,
                OwnerId = board.OwnerId,
                TeamId = board.SharedWithTeamId,
                Order = board.Order,
                DeskIds = [.. global::CrestApps.OrchardCore.Tickets.Boards.TicketBoardSource.TicketQueryOf(board).DeskIds ?? []],
                Columns = [.. board.Columns.Select(column => new ColumnSpec(column.Id, column.Name, [.. column.StatusIds], column.DefaultStatusId, column.Limit))],
            }
            : null);

    /// <summary>
    /// Lists the boards a user may open, in their order.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns>The boards' ids.</returns>
    public Task<IReadOnlyList<string>> VisibleBoardsAsync(ClaimsPrincipal user)
        => _kit.ReadAsync<IReadOnlyList<string>>(async services => [.. (await Boards(services).ListVisibleAsync(user, cancellationToken: TestContext.Current.CancellationToken)).Select(board => board.ItemId)]);

    /// <summary>
    /// Returns whether a user may open a board.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="boardId">The board.</param>
    /// <returns>Whether they may.</returns>
    public Task<bool> CanOpenAsync(ClaimsPrincipal user, string boardId)
        => _kit.ReadAsync(async services => await Boards(services).FindVisibleAsync(user, boardId, TestContext.Current.CancellationToken) is not null);

    /// <summary>
    /// Returns whether a user may arrange or delete a board.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="boardId">The board.</param>
    /// <returns>Whether they may.</returns>
    public Task<bool> CanManageAsync(ClaimsPrincipal user, string boardId)
        => _kit.ReadAsync(async services => await services.GetRequiredService<ICatalog<global::CrestApps.OrchardCore.Boards.Models.Board>>().FindByIdAsync(boardId, TestContext.Current.CancellationToken) is { } board
            && await Boards(services).CanManageAsync(user, board));

    /// <summary>
    /// Returns whether a user may create boards, and whether they may share them.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns>Whether they may create and share boards.</returns>
    public Task<(bool Create, bool Share)> CanCreateAsync(ClaimsPrincipal user)
        => _kit.ReadAsync(async services =>
        {
            var boards = Boards(services);
            var kind = global::CrestApps.OrchardCore.Tickets.Boards.TicketBoardSource.SourceKind;

            return (await boards.CanCreateAsync(user, kind), await boards.CanShareAsync(user, kind));
        });

    /// <summary>
    /// Loads a board's columns as a user sees them.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="boardId">The board.</param>
    /// <param name="search">The text the viewer searches for.</param>
    /// <param name="assignee">Whose tickets the viewer narrows to.</param>
    /// <returns>The columns.</returns>
    public Task<IReadOnlyList<ColumnView>> LoadAsync(ClaimsPrincipal user, string boardId, string search = null, string assignee = null)
        => _kit.ReadAsync<IReadOnlyList<ColumnView>>(async services =>
        {
            var boards = Boards(services);
            var board = await boards.FindVisibleAsync(user, boardId, TestContext.Current.CancellationToken);

            if (board is null)
            {
                return [];
            }

            var columns = await boards.LoadAsync(user, board, new global::CrestApps.OrchardCore.Boards.Models.BoardFilter { Search = search, Assignee = assignee }, TestContext.Current.CancellationToken);

            return [.. columns.Select(column => new ColumnView(
                column.Column.Id,
                [.. column.Statuses.Select(status => status.Id)],
                [.. column.Cards.Select(card => card.Title)],
                column.Total,
                column.Column.Limit))];
        });

    /// <summary>
    /// Drops a card on a column.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="boardId">The board.</param>
    /// <param name="ticketId">The ticket.</param>
    /// <param name="columnId">The column.</param>
    /// <param name="statusId">The status chosen, if any.</param>
    /// <param name="shownStatusId">The status the board showed the ticket in, if any.</param>
    /// <returns>What the move did.</returns>
    public Task<MoveView> MoveAsync(ClaimsPrincipal user, string boardId, string ticketId, string columnId, string statusId = null, string shownStatusId = null)
        => _kit.RunAsync(async services =>
        {
            var boards = Boards(services);
            var board = await boards.FindVisibleAsync(user, boardId, TestContext.Current.CancellationToken);
            var result = await boards.MoveAsync(user, board, new global::CrestApps.OrchardCore.Boards.Models.BoardMove { CardId = ticketId, ColumnId = columnId, StatusId = statusId, ShownStatusId = shownStatusId }, TestContext.Current.CancellationToken);

            return new MoveView(result.Succeeded, result.Changed, result.Stale, [.. result.Choices.Select(status => status.Id)], result.Errors);
        });

    /// <summary>
    /// Runs the <c>TicketBoards</c> recipe step.
    /// </summary>
    /// <param name="step">The step.</param>
    /// <returns>The errors it reported.</returns>
    public Task<IList<string>> ImportAsync(JsonObject step)
        => _kit.RunAsync(services => RecipeRoundTrip.RunAsync(new TicketBoardsRecipeStep(new Lazy<IEnumerable<global::OrchardCore.Recipes.Services.IRecipeStepHandler>>(services.GetRequiredService<IEnumerable<global::OrchardCore.Recipes.Services.IRecipeStepHandler>>)), step));

    private static global::CrestApps.OrchardCore.Boards.Services.IBoardService Boards(IServiceProvider services)
        => services.GetRequiredService<global::CrestApps.OrchardCore.Boards.Services.IBoardService>();
}
