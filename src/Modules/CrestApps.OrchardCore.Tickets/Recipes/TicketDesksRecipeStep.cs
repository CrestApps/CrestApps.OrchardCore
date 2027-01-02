using System.Text.Json.Nodes;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Tickets.Models;

namespace CrestApps.OrchardCore.Tickets.Recipes;

/// <summary>
/// Creates or updates desks, matched by <c>ItemId</c> and then by name, so a recipe can set up the desk the feature
/// creates on its own (named Support) without knowing its id. A rule of the priority matrix may name its priority by
/// <c>PriorityName</c> instead of <c>PriorityId</c>, for the priorities the feature creates on its own.
/// </summary>
internal sealed class TicketDesksRecipeStep : CatalogRecipeStep<TicketDesk>
{
    public const string EntriesName = "Desks";

    public const string PriorityName = "PriorityName";

    private readonly ICatalog<TicketDesk> _desks;
    private readonly ICatalog<TicketPriority> _priorities;

    public TicketDesksRecipeStep(ICatalogManager<TicketDesk> manager, ICatalog<TicketDesk> desks, ICatalog<TicketPriority> priorities)
        : base(TicketsConstants.RecipeSteps.Desks, EntriesName, manager)
    {
        _desks = desks;
        _priorities = priorities;
    }

    protected override async ValueTask<TicketDesk> FindExistingAsync(string id, JsonObject data)
    {
        await ResolvePriorityNamesAsync(data);

        if (await base.FindExistingAsync(id, data) is { } byId)
        {
            return byId;
        }

        var name = data?[nameof(TicketDesk.Name)] is JsonValue value && value.TryGetValue<string>(out var text) ? text?.Trim() : null;

        return string.IsNullOrEmpty(name)
            ? null
            : (await _desks.GetAllAsync()).FirstOrDefault(desk => string.Equals(desk.Name?.Trim(), name, StringComparison.OrdinalIgnoreCase));
    }

    /// <inheritdoc/>
    protected override bool CanImport(System.Text.Json.Nodes.JsonObject token, global::OrchardCore.Recipes.Models.RecipeExecutionContext context)
        => TicketRecipeIds.CanImport(context.Name, token, context);

    // Turns each matrix rule's PriorityName into the PriorityId of the priority with that name.
    private async Task ResolvePriorityNamesAsync(JsonObject data)
    {
        if (data?[nameof(TicketDesk.PriorityMatrix)] is not JsonArray rules)
        {
            return;
        }

        List<TicketPriority> priorities = null;

        foreach (var rule in rules.OfType<JsonObject>())
        {
            if (rule[PriorityName] is not JsonValue value || !value.TryGetValue<string>(out var name) || string.IsNullOrWhiteSpace(name))
            {
                continue;
            }

            priorities ??= [.. await _priorities.GetAllAsync()];

            if (priorities.FirstOrDefault(priority => string.Equals(priority.Name?.Trim(), name.Trim(), StringComparison.OrdinalIgnoreCase)) is { } priority)
            {
                rule[nameof(TicketPriorityRule.PriorityId)] = priority.ItemId;
            }

            rule.Remove(PriorityName);
        }
    }
}
