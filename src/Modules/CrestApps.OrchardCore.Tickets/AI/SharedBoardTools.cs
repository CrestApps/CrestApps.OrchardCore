using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Teams.Services;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tickets.AI;

/// <summary>
/// Deletes a shared ticket board by id. Tickets remain available.
/// </summary>
public sealed class DeleteTicketBoardTool : TicketAITool
{
    public const string TheName = "deleteTicketBoard";

    public DeleteTicketBoardTool()
        : base(""" "id": {"type": "string"}""", "id")
    {
    }

    public override string Name => TheName;

    public override string Description => "Deletes a shared ticket board by id. Tickets remain available.";

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var services = arguments.Services;
        var boards = services.GetRequiredService<ITicketBoardService>();
        var manager = services.GetRequiredService<ICatalogManager<TicketBoard>>();
        var id = Text(arguments, "id");
        var existing = id is null ? null : await boards.FindVisibleAsync(user, id, cancellationToken);
        if (!await boards.CanShareAsync(user) ||
            (arguments.ContainsKey("id") && existing is null) ||
            (existing is not null && (!string.IsNullOrEmpty(existing.OwnerId) || !await boards.CanManageAsync(user, existing))))
        {
            return "Shared board unavailable.";
        }

        return existing is not null && await manager.DeleteAsync(existing, cancellationToken)
            ? "Board deleted."
            : "Board unavailable.";
    }
}

/// <summary>
/// Creates a shared board or edits by id. Omitted settings stay unchanged. Columns and query replace their respective lists and filters. An empty team id shares with everyone. Pinning affects your own menu.
/// </summary>
public sealed class SaveTicketBoardTool : TicketAITool
{
    public const string TheName = "saveTicketBoard";

    public SaveTicketBoardTool()
        : base(""" "id": {"type": "string"}, "name": {"type": "string"}, "description": {"type": "string"}, "sharedWithTeamId": {"type": "string"}, "columns": {"type":"array","items":{"type":"object","properties":{"id":{"type":"string"},"name":{"type":"string"},"statusIds":{"type":"array","items":{"type":"string"}},"defaultStatusId":{"type":"string"},"limit":{"type":"integer"}},"required":["name","statusIds"],"additionalProperties":false}}, "query":{"type":"object","description":"Ticket filters including search, deskIds, priorityIds, teamIds, contentTypes, assignee, requester, accountId, categoryId and sort. Columns determine statuses."}, "pinned": {"type": "boolean"}""")
    {
    }

    public override string Name => TheName;

    public override string Description => "Creates a shared board or edits by id. Omitted settings stay unchanged. Columns and query replace their respective lists and filters. An empty team id shares with everyone. Pinning affects your own menu.";

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var services = arguments.Services;
        var boards = services.GetRequiredService<ITicketBoardService>();
        var manager = services.GetRequiredService<ICatalogManager<TicketBoard>>();
        var id = Text(arguments, "id");
        var existing = id is null ? null : await boards.FindVisibleAsync(user, id, cancellationToken);
        if (!await boards.CanShareAsync(user) ||
            (arguments.ContainsKey("id") && existing is null) ||
            (existing is not null && (!string.IsNullOrEmpty(existing.OwnerId) || !await boards.CanManageAsync(user, existing))))
        {
            return "Shared board unavailable.";
        }

        if (existing is null && !await boards.CanCreateAsync(user))
        {
            return "You may not create boards.";
        }

        var board = existing is null ? await manager.NewAsync(cancellationToken: cancellationToken) : await manager.NewAsync(CatalogDeploymentSerializer.Export(existing), cancellationToken);
        if (existing is not null)
        {
            board.ItemId = existing.ItemId;
        }

        if (arguments.ContainsKey("name"))
        {
            board.Name = Text(arguments, "name");
        }

        if (string.IsNullOrEmpty(board.Name))
        {
            return "Supply a board name.";
        }

        if (arguments.ContainsKey("description"))
        {
            board.Description = Text(arguments, "description");
        }

        if (arguments.ContainsKey("sharedWithTeamId"))
        {
            board.SharedWithTeamId = Text(arguments, "sharedWithTeamId");
            if (board.SharedWithTeamId is not null && (services.GetService<ITeamManager>() is not { } teams ||
                await teams.FindByIdAsync(board.SharedWithTeamId, cancellationToken) is null))
            {
                return "Choose an available team.";
            }
        }

        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            Converters = { new JsonStringEnumConverter() },
        };
        try
        {
            if (arguments.TryGetValue("columns", out var columns))
            {
                board.Columns = JsonSerializer.SerializeToElement(columns).Deserialize<List<TicketBoardColumn>>(options);
                if (board.Columns is null || board.Columns.Any(column => column?.StatusIds is null))
                {
                    return "Supply columns with status ids.";
                }
            }

            if (arguments.TryGetValue("query", out var query))
            {
                board.Query = JsonSerializer.SerializeToElement(query).Deserialize<TicketQuery>(options);
                if (board.Query is null || board.Query.DeskIds is null || board.Query.TeamIds is null ||
                    board.Query.PriorityIds is null || board.Query.ContentTypes is null || board.Query.Take is < 1 or > 100)
                {
                    return "Supply valid board filters.";
                }
            }
        }
        catch (JsonException)
        {
            return "Check the column and query values.";
        }

        var pinned = false;
        if (arguments.ContainsKey("pinned") && !bool.TryParse(Text(arguments, "pinned"), out pinned))
        {
            return "Use true or false for pinned.";
        }

        var validation = await manager.ValidateAsync(board, cancellationToken);
        if (!validation.Succeeded)
        {
            return string.Join(" ", validation.Errors.Select(error => error.ErrorMessage));
        }

        if (existing is null)
        {
            await manager.CreateAsync(board, cancellationToken);
        }
        else
        {
            // The checked copy's settings go onto the stored board: saving the copy itself would store a second one.
            var body = CatalogDeploymentSerializer.Export(board);
            body.Remove(nameof(TicketBoard.Properties));
            body.Remove(nameof(TicketBoard.ItemId));

            await manager.UpdateAsync(existing, body, cancellationToken);
        }

        var pinSaved = !arguments.ContainsKey("pinned") ||
            await services.GetRequiredService<ITicketBoardPins>().SetAsync(user, board.ItemId, pinned, cancellationToken);
        return Json(new { id = board.ItemId, board.Name, pinSaved });
    }
}
