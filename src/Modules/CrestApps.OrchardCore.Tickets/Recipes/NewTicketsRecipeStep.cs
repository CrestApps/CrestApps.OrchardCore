using System.Text.Json.Nodes;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.AspNetCore.Identity;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Records;
using OrchardCore.Recipes.Models;
using OrchardCore.Recipes.Services;
using OrchardCore.Users;
using YesSql;

namespace CrestApps.OrchardCore.Tickets.Recipes;

/// <summary>
/// Creates tickets through the ticket service, naming their desk, priority and assignee by name, such as the sample
/// tickets of a demo site. Each ticket gets its number, routing and service-level targets as a new ticket does, and is
/// created quietly: no e-mail, workflow or webhook. A ticket whose subject a ticket of the same account already has is
/// left alone, so the step can run again.
/// </summary>
/// <remarks>
/// The step only creates. Tickets that already exist travel between sites with Orchard Core's content step.
/// </remarks>
internal sealed class NewTicketsRecipeStep : NamedRecipeStepHandler
{
    /// <summary>
    /// The name of the step's list of tickets.
    /// </summary>
    public const string EntriesName = "Tickets";

    private readonly ITicketService _tickets;
    private readonly ICatalog<TicketDesk> _desks;
    private readonly ICatalog<TicketPriority> _priorities;
    private readonly UserManager<IUser> _users;
    private readonly ISession _session;

    public NewTicketsRecipeStep(
        ITicketService tickets,
        ICatalog<TicketDesk> desks,
        ICatalog<TicketPriority> priorities,
        UserManager<IUser> users,
        ISession session)
        : base(TicketsConstants.RecipeSteps.NewTickets)
    {
        _tickets = tickets;
        _desks = desks;
        _priorities = priorities;
        _users = users;
        _session = session;
    }

    /// <inheritdoc/>
    protected override async Task HandleAsync(RecipeExecutionContext context)
    {
        var desks = (await _desks.GetAllAsync()).ToList();
        var priorities = (await _priorities.GetAllAsync()).ToList();

        foreach (var entry in CatalogRecipeSections.Section(context.Step, EntriesName).OfType<JsonObject>())
        {
            var subject = Text(entry, "Subject");

            if (subject is null)
            {
                context.Errors.Add($"{TicketsConstants.RecipeSteps.NewTickets}: a ticket has no Subject.");

                continue;
            }

            var accountId = Text(entry, "AccountId");

            if (await ExistsAsync(subject, accountId))
            {
                continue;
            }

            var request = new TicketCreateRequest
            {
                ContentType = Text(entry, "ContentType"),
                Subject = subject,
                Body = Text(entry, "Body"),
                AccountId = accountId,
                Channel = Text(entry, "Channel") ?? TicketsConstants.Channels.Import,
                IsImport = true,
            };

            if (Text(entry, "Desk") is { } deskName)
            {
                request.DeskId = desks.FirstOrDefault(desk => string.Equals(desk.Name, deskName, StringComparison.OrdinalIgnoreCase))?.ItemId;

                if (request.DeskId is null)
                {
                    context.Errors.Add($"{TicketsConstants.RecipeSteps.NewTickets}: the desk '{deskName}' of the ticket '{subject}' doesn't exist.");

                    continue;
                }
            }

            if (Text(entry, "Priority") is { } priorityName)
            {
                request.PriorityId = priorities.FirstOrDefault(priority => string.Equals(priority.Name, priorityName, StringComparison.OrdinalIgnoreCase))?.ItemId;

                if (request.PriorityId is null)
                {
                    context.Errors.Add($"{TicketsConstants.RecipeSteps.NewTickets}: the priority '{priorityName}' of the ticket '{subject}' doesn't exist.");

                    continue;
                }
            }

            if (Text(entry, "RequesterName") is not null || Text(entry, "RequesterEmail") is not null)
            {
                request.RequesterContact = new ContactInfo { Name = Text(entry, "RequesterName"), Email = Text(entry, "RequesterEmail") };
            }

            if (Text(entry, "AssigneeUserName") is { } assigneeName)
            {
                var assignee = await _users.FindByNameAsync(assigneeName);

                if (assignee is null)
                {
                    context.Errors.Add($"{TicketsConstants.RecipeSteps.NewTickets}: the assignee '{assigneeName}' of the ticket '{subject}' isn't a user.");

                    continue;
                }

                request.AssigneeId = await _users.GetUserIdAsync(assignee);
            }

            var result = await _tickets.CreateAsync(request);

            if (!result.Succeeded)
            {
                context.Errors.Add($"{TicketsConstants.RecipeSteps.NewTickets}: the ticket '{subject}' wasn't created: {string.Join(" ", result.Errors)}");
            }
        }
    }

    private async Task<bool> ExistsAsync(string subject, string accountId)
    {
        var candidates = await _session.Query<ContentItem, ContentItemIndex>(index => index.DisplayText == subject && index.Latest).ListAsync();

        return candidates.Any(item => item.TryGet<TicketPart>(out var part) && string.Equals(part.AccountId, accountId, StringComparison.Ordinal));
    }

    private static string Text(JsonObject node, string name)
        => node[name] is JsonValue value && value.TryGetValue<string>(out var text) && !string.IsNullOrWhiteSpace(text) ? text.Trim() : null;
}
