using System.Security.Claims;
using System.Text.Json;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.ContentTransfer;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Tickets.ContentTransfer;

/// <summary>
/// Imports open tickets from a file, one row per ticket: its subject, description, type, desk, priority, account,
/// requester and assignee, through the ticket service so each ticket gets its number, desk routing and service-level
/// targets. The tickets are brought in quietly (<see cref="TicketCreateRequest.IsImport"/>): no requester is e-mailed, no
/// workflow starts and no webhook is sent. A row that can't be read or saved fails with its reason.
/// </summary>
internal sealed class TicketsImportTarget : IContentTransferRecordImporter
{
    /// <summary>
    /// The name imports of tickets are filed under.
    /// </summary>
    public const string TargetName = "Tickets.Ticket";

    // What the import keeps in the entry: the previous system's ids already imported, so a resumed import adds none twice.
    private const string ImportedKey = "Tickets.ImportedExternalIds";

    private const string ExternalIdColumn = "ExternalId";
    private const string SubjectColumn = "Subject";
    private const string DescriptionColumn = "Description";
    private const string TypeColumn = "Type";
    private const string DeskColumn = "Desk";
    private const string PriorityColumn = "Priority";
    private const string AccountColumn = "Account";
    private const string RequesterNameColumn = "RequesterName";
    private const string RequesterEmailColumn = "RequesterEmail";
    private const string AssigneeColumn = "Assignee";

    private readonly ITicketService _tickets;
    private readonly IContentManager _contentManager;
    private readonly ICatalog<TicketDesk> _desks;
    private readonly ICatalog<TicketPriority> _priorities;
    private readonly IContentDefinitionManager _contentDefinitionManager;
    private readonly IPartyDirectory _parties;
    private readonly UserManager<IUser> _users;

    internal readonly IStringLocalizer S;

    public TicketsImportTarget(
        ITicketService tickets,
        IContentManager contentManager,
        ICatalog<TicketDesk> desks,
        ICatalog<TicketPriority> priorities,
        IContentDefinitionManager contentDefinitionManager,
        IPartyDirectory parties,
        UserManager<IUser> users,
        IStringLocalizer<TicketsImportTarget> stringLocalizer)
    {
        _tickets = tickets;
        _contentManager = contentManager;
        _desks = desks;
        _priorities = priorities;
        _contentDefinitionManager = contentDefinitionManager;
        _parties = parties;
        _users = users;
        S = stringLocalizer;
    }

    public string Name => TargetName;

    public string DisplayName => S["Open tickets"];

    public bool IsContentType => false;

    public Task<bool> AuthorizeAsync(ClaimsPrincipal user, IAuthorizationService authorizationService)
    {
        ArgumentNullException.ThrowIfNull(authorizationService);

        return authorizationService.AuthorizeAsync(user, TicketsPermissions.ManageTicketSettings);
    }

    public Task<IReadOnlyCollection<ImportColumn>> GetColumnsAsync(CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyCollection<ImportColumn>>(
        [
            new ImportColumn
            {
                Name = ExternalIdColumn,
                Description = S["The ticket's number in the system you are moving from. It starts the first reply, and an import that is resumed or repeated never adds the same one twice."],
            },
            new ImportColumn
            {
                Name = SubjectColumn,
                IsRequired = true,
                Description = S["The ticket's subject."],
            },
            new ImportColumn
            {
                Name = DescriptionColumn,
                Description = S["What was asked, kept as the ticket's first reply."],
            },
            new ImportColumn
            {
                Name = TypeColumn,
                Description = S["The ticket type, by its name or technical name, such as Incident. Empty uses the default ticket type."],
            },
            new ImportColumn
            {
                Name = DeskColumn,
                Description = S["The desk's name. Empty lets the ticket type choose."],
            },
            new ImportColumn
            {
                Name = PriorityColumn,
                Description = S["The priority's name, such as High. Empty lets the desk choose."],
            },
            new ImportColumn
            {
                Name = AccountColumn,
                Description = S["The account the ticket is for, by name or id."],
            },
            new ImportColumn
            {
                Name = RequesterNameColumn,
                Description = S["The name of the person who asked."],
            },
            new ImportColumn
            {
                Name = RequesterEmailColumn,
                Description = S["The e-mail address of the person who asked."],
            },
            new ImportColumn
            {
                Name = AssigneeColumn,
                Description = S["The user name or e-mail address of the agent the ticket is assigned to. Empty leaves it to the desk's assignment."],
            },
        ]);

    public async Task ImportAsync(ContentTransferImportBatch batch, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(batch);

        var desks = (await _desks.GetAllAsync(cancellationToken)).ToList();
        var priorities = (await _priorities.GetAllAsync(cancellationToken)).ToList();
        var types = (await _contentDefinitionManager.ListTypeDefinitionsAsync())
            .Where(type => type.Parts.Any(part => part.PartDefinition.Name == TicketsConstants.PartName))
            .ToList();
        var imported = batch.Entry.Properties[ImportedKey]?.Deserialize<HashSet<string>>() ?? new HashSet<string>(StringComparer.Ordinal);

        foreach (var row in batch.Rows.Where(row => !row.Failed))
        {
            var externalId = Value(row, ExternalIdColumn);

            if (externalId is not null && imported.Contains(externalId))
            {
                continue;
            }

            var (request, error) = await ReadAsync(row, desks, priorities, types, cancellationToken);

            if (error is not null)
            {
                row.Fail(error, S["Could not be read"]);

                continue;
            }

            if (externalId is not null)
            {
                // Each ticket is saved at once, but which rows were imported only after the whole batch. An import that
                // stopped in between, or a file imported again after an error, finds the ticket by its id, which is made
                // from the previous system's; with the subject, as two systems can use the same numbers.
                var ticketId = TicketIdOf(externalId, request.Subject);

                if (await _tickets.GetAsync(ticketId) is not null)
                {
                    imported.Add(externalId);

                    continue;
                }

                request.Ticket = await _contentManager.NewAsync(request.ContentType ?? TicketsConstants.DefaultContentType);
                request.Ticket.ContentItemId = ticketId;
                request.Body = string.IsNullOrEmpty(request.Body)
                    ? S["Ticket {0} in the previous system.", externalId]
                    : S["Ticket {0} in the previous system.", externalId] + Environment.NewLine + Environment.NewLine + request.Body;
            }

            var result = await _tickets.CreateAsync(request, cancellationToken);

            if (!result.Succeeded)
            {
                row.Fail(string.Join(" ", result.Errors), S["Not imported"]);

                continue;
            }

            if (externalId is not null)
            {
                imported.Add(externalId);
            }
        }

        batch.Entry.Properties[ImportedKey] = JsonSerializer.SerializeToNode(imported);
    }

    /// <summary>
    /// Gives the id of the ticket a row is imported as: the same ticket of the previous system always gets the same one.
    /// </summary>
    /// <param name="externalId">The ticket's number in the previous system.</param>
    /// <param name="subject">Its subject.</param>
    /// <returns>The id.</returns>
    internal static string TicketIdOf(string externalId, string subject)
        => StableIds.From("ticket-import", externalId, subject);

    // Reads one row into a request. Returns why it can't, or null.
    private async Task<(TicketCreateRequest Request, string Error)> ReadAsync(
        ContentTransferImportRow row,
        List<TicketDesk> desks,
        List<TicketPriority> priorities,
        List<ContentTypeDefinition> types,
        CancellationToken cancellationToken)
    {
        var request = new TicketCreateRequest
        {
            Subject = Value(row, SubjectColumn),
            Body = Value(row, DescriptionColumn),
            Channel = TicketsConstants.Channels.Import,
            IsImport = true,
        };

        if (request.Subject is null)
        {
            return (null, S["Give the ticket's subject."]);
        }

        if (Value(row, TypeColumn) is { } typeText)
        {
            var type = types.FirstOrDefault(candidate => string.Equals(candidate.Name, typeText, StringComparison.OrdinalIgnoreCase))
                ?? types.FirstOrDefault(candidate => string.Equals(candidate.DisplayName, typeText, StringComparison.OrdinalIgnoreCase));

            if (type is null)
            {
                return (null, S["No ticket type is named {0}.", typeText]);
            }

            request.ContentType = type.Name;
        }

        if (Value(row, DeskColumn) is { } deskText)
        {
            var desk = desks.FirstOrDefault(candidate => string.Equals(candidate.Name, deskText, StringComparison.OrdinalIgnoreCase));

            if (desk is null)
            {
                return (null, S["No desk is named {0}.", deskText]);
            }

            request.DeskId = desk.ItemId;
        }

        if (Value(row, PriorityColumn) is { } priorityText)
        {
            var priority = priorities.FirstOrDefault(candidate => string.Equals(candidate.Name, priorityText, StringComparison.OrdinalIgnoreCase));

            if (priority is null)
            {
                return (null, S["No priority is named {0}.", priorityText]);
            }

            request.PriorityId = priority.ItemId;
        }

        if (Value(row, AccountColumn) is { } accountText)
        {
            var account = await _parties.FindOneAsync(PartyKinds.Account, accountText, cancellationToken);

            if (!account.Found)
            {
                return (null, account.Matches == 0
                    ? S["No account is named {0}.", accountText]
                    : S["More than one account is named {0}: give its id.", accountText]);
            }

            request.AccountId = account.Party.Id;
        }

        var requesterName = Value(row, RequesterNameColumn);
        var requesterEmail = Value(row, RequesterEmailColumn);

        if (requesterName is not null || requesterEmail is not null)
        {
            request.RequesterContact = new ContactInfo { Name = requesterName, Email = requesterEmail };
        }

        if (Value(row, AssigneeColumn) is { } assigneeText)
        {
            var user = await _users.FindByNameAsync(assigneeText) ?? await _users.FindByEmailAsync(assigneeText);

            if (user is null)
            {
                return (null, S["No user has the user name or e-mail address {0}.", assigneeText]);
            }

            request.AssigneeId = await _users.GetUserIdAsync(user);
        }

        return (request, null);
    }

    private static string Value(ContentTransferImportRow row, string column)
        => row.Get(column) is { } value && !string.IsNullOrWhiteSpace(value) ? value.Trim() : null;
}
