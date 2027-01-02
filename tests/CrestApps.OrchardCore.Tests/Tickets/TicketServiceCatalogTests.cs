using CrestApps.Core.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Tickets.Core.Services;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Tests.Tickets;

/// <summary>
/// The service catalog additions to ticket categories (WP04-T03, decision D-14): the audience by account enforced on
/// submit, the category's approval before work, and the fulfilment template's child tickets once approved.
/// </summary>
public sealed class TicketServiceCatalogTests
{
    private const string Approver = "4tkapprover000000000000000";
    private const string FulfilmentTemplateId = "4tkfulfiltemplate000000000";

    private static readonly TicketCategory _laptop = new()
    {
        Id = "laptop",
        Name = "New laptop",
        Path = "/laptop/",
        CustomersCanChoose = true,
        AccountIds = ["acme"],
        ApprovalSteps = [new TicketApprovalStepDefinition { Name = "Manager", ApproverIds = [Approver] }],
        FulfilmentTemplateId = FulfilmentTemplateId,
    };

    [Fact]
    public async Task Submit_CategoryOutsideAudience_Refused()
    {
        // Arrange
        await using var kit = await CreateKitAsync(withApprovals: false);

        // Act
        var outside = await SubmitAsync(kit, accountId: "globex");
        var noAccount = await SubmitAsync(kit, accountId: null);
        var inside = await SubmitAsync(kit, accountId: "acme");
        var byAgent = await kit.RunAsync(services => services.GetRequiredService<ITicketService>().CreateAsync(new TicketCreateRequest
        {
            Subject = "A laptop for a visitor",
            DeskId = "support",
            CategoryId = _laptop.Id,
            AccountId = "globex",
            Channel = TicketsConstants.Channels.Agent,
        }, TestContext.Current.CancellationToken));

        // Assert: refused to a customer of another account or none; agents may file it for anyone.
        Assert.Equal("This category isn't offered to your account.", Assert.Single(outside.Errors));
        Assert.False(noAccount.Succeeded);
        Assert.True(inside.Succeeded, string.Join("; ", inside.Errors));
        Assert.True(byAgent.Succeeded, string.Join("; ", byAgent.Errors));
    }

    [Fact]
    public async Task Submit_WithPolicy_StartsApproval()
    {
        // Arrange
        await using var kit = await CreateKitAsync(withApprovals: true);

        // Act
        var result = await SubmitAsync(kit, accountId: "acme");
        var ticket = await kit.GetAsync(result.Ticket.ContentItemId);
        var approval = ticket.GetOrCreate<TicketPart>().Approval;

        // Assert: the category's step, not the ticket type's (which has none).
        Assert.Equal(TicketApprovalState.Pending, approval.State);
        Assert.Equal("Manager", Assert.Single(approval.Steps).Name);
        Assert.Equal([Approver], approval.Steps[0].ApproverIds);
        Assert.Equal(TicketKit.Pending.ItemId, ticket.GetOrCreate<TicketPart>().StatusId);
    }

    [Fact]
    public async Task Approved_CreatesFulfilmentChildren()
    {
        // Arrange
        await using var kit = await CreateKitAsync(withApprovals: true);
        var request = await SubmitAsync(kit, accountId: "acme");
        var requestId = request.Ticket.ContentItemId;
        var childrenBefore = await ChildrenAsync(kit, requestId);

        // Act
        var decided = await kit.RunAsync(services => services.GetRequiredService<ITicketService>().DecideApprovalAsync(requestId, Approver, "approver", approve: true, comment: null, TestContext.Current.CancellationToken));
        var children = await ChildrenAsync(kit, requestId);
        var again = await kit.RunAsync(services => services.GetRequiredService<TicketFulfilment>().FulfilWhenReadyAsync(requestId, TestContext.Current.CancellationToken));
        var entries = await kit.EntriesAsync(requestId);

        // Assert: nothing while it waited; the template's two children once approved, once only, with a note.
        Assert.True(decided.Succeeded, string.Join("; ", decided.Errors));
        Assert.Empty(childrenBefore);
        Assert.Equal(["Order the laptop", "Set up the laptop"], children.Select(child => child.DisplayText).Order(StringComparer.Ordinal));
        Assert.All(children, child => Assert.Equal("acme", child.GetOrCreate<TicketPart>().AccountId));
        Assert.Null(again);
        Assert.Equal(2, (await ChildrenAsync(kit, requestId)).Count);
        Assert.Contains(entries, entry => entry.Kind == TicketsConstants.EntryKinds.Note && entry.Body.StartsWith("Fulfilment: opened", StringComparison.Ordinal));
    }

    [Fact]
    public void Category_IsOfferedTo_EveryAccountWhenItNamesNone()
    {
        // Arrange
        var open = new TicketCategory { Id = "printer" };

        // Act and assert
        Assert.True(open.IsOfferedTo(null));
        Assert.True(open.IsOfferedTo("globex"));
        Assert.True(_laptop.IsOfferedTo("acme"));
        Assert.False(_laptop.IsOfferedTo("globex"));
        Assert.False(_laptop.IsOfferedTo(null));
    }

    private static Task<TicketResult> SubmitAsync(TicketKit kit, string accountId)
        => kit.RunAsync(services => services.GetRequiredService<ITicketService>().CreateAsync(new TicketCreateRequest
        {
            Subject = "A laptop for the new starter",
            Body = "Robin starts on Monday.",
            DeskId = "support",
            CategoryId = _laptop.Id,
            AccountId = accountId,
            Channel = TicketsConstants.Channels.Portal,
        }, TestContext.Current.CancellationToken));

    // The tickets that name the request as their parent.
    private static Task<List<ContentItem>> ChildrenAsync(TicketKit kit, string parentId)
        => kit.ReadAsync(async services =>
        {
            var (tickets, _) = await services.GetRequiredService<ITicketService>().ListAsync(new TicketScopedQuery { Query = new TicketQuery { Take = 100 }, AllDeskIds = ["support"] }, TestContext.Current.CancellationToken);

            return tickets.Where(ticket => ticket.GetOrCreate<TicketPart>().Links.Any(link => link.Kind == TicketLinkKinds.Parent && link.Record.Id == parentId)).ToList();
        });

    private static Task<TicketKit> CreateKitAsync(bool withApprovals)
    {
        var templates = new InMemoryCatalog<TicketTemplate>();
        templates.Entries.Add(new TicketTemplate
        {
            ItemId = FulfilmentTemplateId,
            Name = "Laptop fulfilment",
            TicketType = TicketsConstants.DefaultContentType,
            Children =
            [
                new TicketTemplateChild { Subject = "Order the laptop" },
                new TicketTemplateChild { Subject = "Set up the laptop" },
            ],
        });

        return TicketKit.CreateAsync(configureServices: services =>
        {
            services.AddSingleton<ITicketCategoryService>(new FixedCategories(_laptop));
            services.AddSingleton<ICatalog<TicketTemplate>>(templates);
            services.AddScoped<ITicketTemplateService, DefaultTicketTemplateService>();
            services.AddScoped<TicketFulfilment>();
            services.AddLazy<TicketFulfilment>();

            if (withApprovals)
            {
                services.AddScoped<ITicketObserver, TicketApprovalStarter>();
            }

            services.AddScoped<ITicketObserver, TicketFulfilmentObserver>();
        });
    }

    private sealed class FixedCategories : ITicketCategoryService
    {
        private readonly TicketCategory[] _categories;

        public FixedCategories(params TicketCategory[] categories)
        {
            _categories = categories;
        }

        public Task<IReadOnlyList<TicketCategory>> ListAsync(string contentType, bool customersOnly = false, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<TicketCategory>>(_categories);

        public Task<TicketCategory> FindAsync(string contentType, string categoryId, CancellationToken cancellationToken = default)
            => Task.FromResult(_categories.FirstOrDefault(category => category.Id == categoryId));
    }
}
