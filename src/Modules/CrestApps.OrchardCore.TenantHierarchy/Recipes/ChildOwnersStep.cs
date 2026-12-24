using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.TenantHierarchy.Core.Services;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using CrestApps.OrchardCore.TenantHierarchy.Services;
using OrchardCore.Recipes.Models;
using OrchardCore.Recipes.Services;

namespace CrestApps.OrchardCore.TenantHierarchy.Recipes;

/// <summary>
/// Sets the records child tenants belong to from a <c>TenantHierarchyChildOwners</c> recipe step. The step never creates
/// a child tenant: it links the ones the parent tenant has.
/// </summary>
/// <remarks>
/// <code>
/// { "name": "TenantHierarchyChildOwners", "Owners": [
///   { "ChildSlug": "north", "Owner": "Content:4tavbrp2vq0hhvwmbz4jqnhzxe" },
///   { "ChildSlug": "south", "Owner": "" } ] }
/// </code>
/// A child tenant is named by its registry entry id (<c>ChildEntryId</c>), or by its <c>ChildSlug</c> when the entry id
/// isn't known on this site. An empty <c>Owner</c> takes the owner away.
/// </remarks>
internal sealed class ChildOwnersStep : NamedRecipeStepHandler
{
    public const string EntriesName = "Owners";

    private readonly ChildTenantManager _manager;
    private readonly ChildTenantOwnerService _ownerService;
    private readonly ChildTenantEntryStore _entryStore;

    public ChildOwnersStep(ChildTenantManager manager, ChildTenantOwnerService ownerService, ChildTenantEntryStore entryStore)
        : base(TenantHierarchyConstants.Recipes.ChildOwners)
    {
        _manager = manager;
        _ownerService = ownerService;
        _entryStore = entryStore;
    }

    /// <summary>
    /// Writes the owner of a child tenant the way this step reads it.
    /// </summary>
    /// <param name="entry">The child tenant.</param>
    /// <returns>The JSON of the owner.</returns>
    internal static JsonObject Export(ChildTenantEntry entry)
        => new()
        {
            ["ChildEntryId"] = entry.EntryId,
            ["ChildSlug"] = entry.Slug,
            ["Owner"] = entry.Owner.IsEmpty ? string.Empty : entry.Owner.ToString(),
        };

    /// <summary>
    /// Reads the owner of a child tenant.
    /// </summary>
    /// <param name="node">The JSON of the owner.</param>
    /// <returns>The request, or <see langword="null"/> when the JSON has no <c>Owner</c>, not even an empty one.</returns>
    internal static ChildOwnerRequest Read(JsonObject node)
        => node["Owner"] is JsonValue value && value.TryGetValue<string>(out var owner)
            ? new ChildOwnerRequest(Text(node, "ChildEntryId"), Text(node, "ChildSlug"), string.IsNullOrWhiteSpace(owner) ? null : owner.Trim())
            : null;

    protected override async Task HandleAsync(RecipeExecutionContext context)
    {
        foreach (var node in (context.Step[EntriesName] as JsonArray ?? []).OfType<JsonObject>())
        {
            if (Read(node) is not { } request)
            {
                context.Errors.Add($"A child tenant in the {TenantHierarchyConstants.Recipes.ChildOwners} step needs an Owner. An empty one takes the owner away.");

                continue;
            }

            var entry = (string.IsNullOrEmpty(request.ChildEntryId) ? null : await _entryStore.FindByEntryIdAsync(request.ChildEntryId))
                ?? (string.IsNullOrEmpty(request.ChildSlug) ? null : await _entryStore.FindBySlugAsync(request.ChildSlug));

            if (entry is null)
            {
                context.Errors.Add($"The {TenantHierarchyConstants.Recipes.ChildOwners} step names a child tenant that doesn't exist: '{request.ChildSlug ?? request.ChildEntryId}'.");

                continue;
            }

            var owner = default(RecordRef);

            if (request.Owner is not null && !_ownerService.TryRead(request.Owner, out owner))
            {
                context.Errors.Add($"The owner of '{entry.Slug}' in the {TenantHierarchyConstants.Recipes.ChildOwners} step is not a record: '{request.Owner}'. Write it as Kind:Id.");

                continue;
            }

            var result = await _manager.SetOwnerAsync(entry.EntryId, owner);

            if (!result.Succeeded)
            {
                context.Errors.Add($"The owner of '{entry.Slug}' in the {TenantHierarchyConstants.Recipes.ChildOwners} step was refused: {result.Error}");
            }
        }
    }

    private static string Text(JsonObject node, string name)
        => node[name] is JsonValue value && value.TryGetValue<string>(out var text) && !string.IsNullOrWhiteSpace(text) ? text.Trim() : null;
}
