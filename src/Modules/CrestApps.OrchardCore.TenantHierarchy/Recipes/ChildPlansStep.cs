using System.Globalization;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.TenantHierarchy.Core.Services;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using CrestApps.OrchardCore.TenantHierarchy.Services;
using OrchardCore.Recipes.Models;
using OrchardCore.Recipes.Services;

namespace CrestApps.OrchardCore.TenantHierarchy.Recipes;

/// <summary>
/// The <c>TenantHierarchyChildPlans</c> step: what child tenants may use. It follows the rules of the edit page, so a feature
/// profile the platform doesn't allow is refused, and a plan that a module keeps up to date is left alone.
/// </summary>
internal sealed class ChildPlansStep : NamedRecipeStepHandler
{
    /// <summary>
    /// The property of the step that holds the plans.
    /// </summary>
    public const string EntriesName = "Plans";

    private const string DateFormat = "yyyy-MM-dd";

    private readonly ChildTenantManager _manager;
    private readonly ChildTenantEntryStore _entryStore;

    /// <summary>
    /// Initializes a new instance of the <see cref="ChildPlansStep"/> class.
    /// </summary>
    /// <param name="manager">The child tenant manager.</param>
    /// <param name="entryStore">The registry of child tenants.</param>
    public ChildPlansStep(ChildTenantManager manager, ChildTenantEntryStore entryStore)
        : base(TenantHierarchyConstants.Recipes.ChildPlans)
    {
        _manager = manager;
        _entryStore = entryStore;
    }

    /// <summary>
    /// Writes the plan of a child tenant the way the step reads it.
    /// </summary>
    /// <param name="entry">The registry entry, which has a plan.</param>
    internal static JsonObject Export(ChildTenantEntry entry)
    {
        var plan = entry.Plan;
        var limits = new JsonObject();

        foreach (var (kind, limit) in plan.Limits.OrderBy(limit => limit.Key, StringComparer.Ordinal))
        {
            limits[kind] = limit;
        }

        return new JsonObject
        {
            ["ChildEntryId"] = entry.EntryId,
            ["ChildSlug"] = entry.Slug,
            ["Plan"] = new JsonObject
            {
                [nameof(ChildTenantPlan.PlanId)] = plan.PlanId,
                [nameof(ChildTenantPlan.PlanVersionId)] = plan.PlanVersionId,
                [nameof(ChildTenantPlan.Name)] = plan.Name,
                [nameof(ChildTenantPlan.FeatureProfile)] = plan.FeatureProfile,
                [nameof(ChildTenantPlan.Limits)] = limits,
                [nameof(ChildTenantPlan.Exceptions)] = new JsonArray([.. plan.Exceptions.Select(exception => (JsonNode)new JsonObject
                {
                    [nameof(ChildTenantLimitException.Kind)] = exception.Kind,
                    [nameof(ChildTenantLimitException.Limit)] = exception.Limit,
                    [nameof(ChildTenantLimitException.EndsOn)] = exception.EndsOn.ToString(DateFormat, CultureInfo.InvariantCulture),
                    [nameof(ChildTenantLimitException.Reason)] = exception.Reason,
                    [nameof(ChildTenantLimitException.GrantedBy)] = exception.GrantedBy,
                })]),
            },
        };
    }

    /// <summary>
    /// Reads a plan, or returns <see langword="false"/> when the node is not one.
    /// </summary>
    /// <param name="node">The node of the <c>Plan</c> property.</param>
    /// <param name="plan">The plan, or <see langword="null"/> when the node takes the plan away.</param>
    internal static bool TryRead(JsonNode node, out ChildTenantPlan plan)
    {
        plan = null;

        if (node is null)
        {
            return true;
        }

        if (node is not JsonObject values)
        {
            return false;
        }

        var read = new ChildTenantPlan
        {
            PlanId = Text(values, nameof(ChildTenantPlan.PlanId)),
            PlanVersionId = Text(values, nameof(ChildTenantPlan.PlanVersionId)),
            Name = Text(values, nameof(ChildTenantPlan.Name)),
            FeatureProfile = Text(values, nameof(ChildTenantPlan.FeatureProfile)),
        };

        foreach (var (kind, value) in values[nameof(ChildTenantPlan.Limits)] as JsonObject ?? [])
        {
            if (!TryReadNumber(value, out var limit))
            {
                return false;
            }

            read.Limits[kind] = limit;
        }

        foreach (var item in values[nameof(ChildTenantPlan.Exceptions)] as JsonArray ?? [])
        {
            if (item is not JsonObject exception ||
                !TryReadNumber(exception[nameof(ChildTenantLimitException.Limit)], out var limit) ||
                !DateOnly.TryParseExact(Text(exception, nameof(ChildTenantLimitException.EndsOn)), DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var endsOn))
            {
                return false;
            }

            read.Exceptions.Add(new ChildTenantLimitException
            {
                Kind = Text(exception, nameof(ChildTenantLimitException.Kind)),
                Limit = limit,
                EndsOn = endsOn,
                Reason = Text(exception, nameof(ChildTenantLimitException.Reason)),
                GrantedBy = Text(exception, nameof(ChildTenantLimitException.GrantedBy)),
            });
        }

        plan = read.IsEmpty ? null : read;

        return true;
    }

    /// <inheritdoc/>
    protected override async Task HandleAsync(RecipeExecutionContext context)
    {
        const string step = TenantHierarchyConstants.Recipes.ChildPlans;

        foreach (var node in (context.Step[EntriesName] as JsonArray ?? []).OfType<JsonObject>())
        {
            var id = Text(node, "ChildEntryId");
            var slug = Text(node, "ChildSlug");

            if (!node.ContainsKey("Plan") || !TryRead(node["Plan"], out var plan))
            {
                context.Errors.Add($"The plan of '{slug ?? id}' in the {step} step can't be read. Limits are whole numbers, and an exception ends on a date such as 2027-01-31.");

                continue;
            }

            var entry = (id is null ? null : await _entryStore.FindByEntryIdAsync(id))
                ?? (slug is null ? null : await _entryStore.FindBySlugAsync(slug));

            if (entry is null)
            {
                context.Errors.Add($"The {step} step names a child tenant that doesn't exist: '{slug ?? id}'.");

                continue;
            }

            // Changing the plan saves the session, which lets go of the entry.
            slug = entry.Slug;
            var (result, _, _, _) = await _manager.SetPlanAsync(entry.EntryId, plan);

            if (!result.Succeeded)
            {
                context.Errors.Add($"The plan of '{slug}' in the {step} step was refused: {result.Error}");
            }
        }
    }

    private static bool TryReadNumber(JsonNode node, out long value)
    {
        value = 0;

        return node is JsonValue number && number.TryGetValue(out value);
    }

    private static string Text(JsonObject node, string name)
        => node[name] is JsonValue value && value.TryGetValue<string>(out var text) && !string.IsNullOrWhiteSpace(text) ? text.Trim() : null;
}
