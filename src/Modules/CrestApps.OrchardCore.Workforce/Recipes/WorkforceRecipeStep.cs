using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Teams.Core;
using CrestApps.OrchardCore.Teams.Services;
using CrestApps.OrchardCore.Workforce.Core;
using CrestApps.OrchardCore.Workforce.Models;
using CrestApps.OrchardCore.Workforce.Services;
using OrchardCore.Recipes.Models;
using OrchardCore.Recipes.Services;

namespace CrestApps.OrchardCore.Workforce.Recipes;

/// <summary>
/// Imports the Workforce step: activity codes (by id or name), teams (by id or name, with the parent by
/// <c>parentName</c> in any order, and their Workforce settings) and workers (by id, employee number or user, with their teams by <c>teamName</c>).
/// Every record goes through its manager, so it is validated and each team gets its calendar.
/// </summary>
internal sealed class WorkforceRecipeStep : NamedRecipeStepHandler
{
    internal static readonly JsonSerializerOptions JsonOptions = RecipeImport.JsonOptions;

    private readonly IActivityCodeManager _activityCodeManager;
    private readonly ITeamManager _teamManager;
    private readonly IStaffMemberManager _workerManager;

    public WorkforceRecipeStep(
        IActivityCodeManager activityCodeManager,
        ITeamManager teamManager,
        IStaffMemberManager workerManager)
        : base(WorkforceConstants.RecipeStepName)
    {
        _activityCodeManager = activityCodeManager;
        _teamManager = teamManager;
        _workerManager = workerManager;
    }

    protected override async Task HandleAsync(RecipeExecutionContext context)
    {
        await ImportActivityCodesAsync(context);
        await ImportTeamsAsync(context);
        await ImportWorkersAsync(context);
    }

    private async Task ImportActivityCodesAsync(RecipeExecutionContext context)
    {
        var existing = (await _activityCodeManager.GetAllAsync()).ToList();

        foreach (var node in Nodes(context, "ActivityCodes"))
        {
            var incoming = Read<ActivityCode>(context, node, "ActivityCodes");

            if (incoming is null)
            {
                continue;
            }

            var match = existing.FirstOrDefault(code => code.ItemId == incoming.ItemId)
                ?? existing.FirstOrDefault(code => WorkforceNames.Normalize(code.Name) == WorkforceNames.Normalize(incoming.Name));

            if (await SaveAsync(context, _activityCodeManager, incoming, match, "activity code") is { } saved && match is null)
            {
                existing.Add(saved);
            }
        }
    }

    private async Task ImportTeamsAsync(RecipeExecutionContext context)
    {
        // The generic team fields are imported as the Teams step does; the Workforce fields sit beside them.
        await TeamRecipeImport.ImportAsync(_teamManager, Nodes(context, "Teams"), context.Errors, WorkforceConstants.RecipeStepName, (node, team) =>
        {
            var incoming = Read<WorkforceTeamSettings>(context, node, "Teams") ?? new WorkforceTeamSettings();

            // Recipes written before teams had an address kept it on the Workforce location, as one line.
            if (team.Address is null
                && Find(node, "location") is JsonObject location
                && Find(location, "address") is JsonValue legacy
                && legacy.TryGetValue<string>(out var line)
                && !string.IsNullOrWhiteSpace(line))
            {
                team.Address = new global::CrestApps.OrchardCore.Addresses.Models.Address { AddressLine1 = line.Trim() };
            }

            team.AlterWorkforceSettings(settings =>
            {
                // The calendar belongs to the site; an imported team keeps the one it has here.
                settings.Location = incoming.Location;
                settings.LeadWorkerId = incoming.LeadWorkerId;
                settings.OpenShiftClaimPolicy = incoming.OpenShiftClaimPolicy;
                settings.ShiftTradesNeedApproval = incoming.ShiftTradesNeedApproval;
                settings.TimeOffShiftHandling = incoming.TimeOffShiftHandling;
                settings.TimeClockPolicyId = incoming.TimeClockPolicyId;
            });
        });
    }

    private async Task ImportWorkersAsync(RecipeExecutionContext context)
    {
        var teams = await _teamManager.GetAllAsync();

        foreach (var node in Nodes(context, "Workers"))
        {
            var incoming = Read<StaffMember>(context, node, "Workers");

            if (incoming is null || !ReadLegacyWorkerValues(context, node, incoming))
            {
                continue;
            }

            var memberships = node["teamMemberships"] as JsonArray ?? [];
            var missingTeam = false;

            for (var i = 0; i < incoming.TeamMemberships.Count && i < memberships.Count; i++)
            {
                var teamName = memberships[i]?["teamName"]?.GetValue<string>();

                if (string.IsNullOrWhiteSpace(teamName))
                {
                    continue;
                }

                var team = teams.FirstOrDefault(item => WorkforceNames.Normalize(item.Name) == WorkforceNames.Normalize(teamName));

                if (team is null)
                {
                    context.Errors.Add($"The worker '{incoming.DisplayName}' in the Workforce step belongs to a team that doesn't exist: '{teamName}'.");
                    missingTeam = true;

                    break;
                }

                incoming.TeamMemberships[i].TeamId = team.ItemId;
            }

            if (missingTeam)
            {
                continue;
            }

            var match = (string.IsNullOrEmpty(incoming.ItemId) ? null : await _workerManager.FindByIdAsync(incoming.ItemId))
                ?? await _workerManager.FindByEmployeeNumberAsync(incoming.EmployeeNumber)
                ?? await _workerManager.FindByUserIdAsync(incoming.UserId);

            await SaveAsync(context, _workerManager, incoming, match, "worker");
        }
    }

    /// <summary>
    /// Reads the values recipes written before workers became staff members kept on the worker itself: the manager as
    /// <c>managerWorkerId</c>, and the scheduling values that now live in the staff member's
    /// <see cref="WorkforceStaffSettings"/> properties. A value given this way wins over the one in the properties.
    /// </summary>
    /// <returns><see langword="false"/> when a value can't be read; the error is reported.</returns>
    private static bool ReadLegacyWorkerValues(RecipeExecutionContext context, JsonObject node, StaffMember staff)
    {
        try
        {
            if (string.IsNullOrEmpty(staff.ManagerId)
                && Find(node, "managerWorkerId") is JsonValue manager
                && manager.TryGetValue<string>(out var managerId))
            {
                staff.ManagerId = managerId;
            }

            if (Find(node, nameof(WorkforceStaffSettings.MinHoursPerWeek)) is { } minHoursPerWeek)
            {
                staff.MinHoursPerWeek = minHoursPerWeek.Deserialize<decimal?>(JsonOptions);
            }

            if (Find(node, nameof(WorkforceStaffSettings.MaxHoursPerWeek)) is { } maxHoursPerWeek)
            {
                staff.MaxHoursPerWeek = maxHoursPerWeek.Deserialize<decimal?>(JsonOptions);
            }

            if (Find(node, nameof(WorkforceStaffSettings.MaxHoursPerDay)) is { } maxHoursPerDay)
            {
                staff.MaxHoursPerDay = maxHoursPerDay.Deserialize<decimal?>(JsonOptions);
            }

            if (Find(node, nameof(WorkforceStaffSettings.Availability)) is JsonArray availability)
            {
                staff.Availability = availability.Deserialize<List<AvailabilityWindow>>(JsonOptions);
            }

            return true;
        }
        catch (JsonException ex)
        {
            context.Errors.Add($"An entry of Workers in the Workforce step can't be read: {ex.Message}");

            return false;
        }
    }

    private static JsonNode Find(JsonObject json, string name)
    {
        var key = json.Select(pair => pair.Key).FirstOrDefault(candidate => string.Equals(candidate, name, StringComparison.OrdinalIgnoreCase));

        return key is null ? null : json[key];
    }

    private static async Task<T> SaveAsync<T>(RecipeExecutionContext context, ICatalogManager<T> manager, T incoming, T existing, string label)
        where T : CatalogItem
    {
        var target = existing ?? await manager.NewAsync();
        var id = existing?.ItemId ?? (string.IsNullOrEmpty(incoming.ItemId) ? target.ItemId : incoming.ItemId);

        CopyValues(incoming, target);
        target.ItemId = id;

        var validation = await manager.ValidateAsync(target);

        if (!validation.Succeeded)
        {
            context.Errors.Add($"A {label} in the Workforce step was refused: {string.Join(" ", validation.Errors.Select(error => error.ErrorMessage))}");

            return null;
        }

        if (existing is null)
        {
            await manager.CreateAsync(target);
        }
        else
        {
            await manager.UpdateAsync(target);
        }

        return target;
    }

    private static void CopyValues<T>(T source, T target)
    {
        foreach (var property in typeof(T).GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (property.CanRead && property.CanWrite && property.GetIndexParameters().Length == 0 && property.Name is not ("CreatedUtc" or "ModifiedUtc"))
            {
                property.SetValue(target, property.GetValue(source));
            }
        }
    }

    private static IEnumerable<JsonObject> Nodes(RecipeExecutionContext context, string section)
    {
        return (context.Step[section] as JsonArray ?? []).OfType<JsonObject>();
    }

    private static T Read<T>(RecipeExecutionContext context, JsonObject node, string section)
        where T : class
    {
        try
        {
            return node.Deserialize<T>(JsonOptions);
        }
        catch (JsonException ex)
        {
            context.Errors.Add($"An entry of {section} in the Workforce step can't be read: {ex.Message}");

            return null;
        }
    }
}
