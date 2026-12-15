using System.Reflection;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Schema;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Workforce.Models;
using CrestApps.OrchardCore.Workforce.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;
using YesSql;

namespace CrestApps.OrchardCore.Workforce.Core.Services;

internal interface IWorkforceSetting
{
    string Kind { get; }

    Task<object> ExecuteAsync(IServiceProvider services, ClaimsPrincipal user, string operation, string id, JsonObject values, CancellationToken token);
}

internal interface IWorkforceSettingUsage
{
    Task<bool> IsUsedAsync(IServiceProvider services, string kind, string id, CancellationToken token);
}

internal static class WorkforceSetting
{
    internal static void AddSetting<T, TManager>(this IServiceCollection services, string kind, Permission permission, params string[] fields)
        where T : CatalogItem, new()
        where TManager : ICatalogManager<T>
        => services.AddSingleton<IWorkforceSetting>(new Setting<T>(kind, permission, fields, sp => sp.GetRequiredService<TManager>()));

    internal static void AddCoverageSetting(this IServiceCollection services, params string[] fields)
        => services.AddSingleton<IWorkforceSetting>(new Setting<CoverageRequirement>("coverageRequirement", WorkforcePermissions.ManageSchedules, fields, null));

    // Nested rows have no index. Stream a single typed query so page boundaries cannot skip a reference.
    internal static async Task<bool> AnyAsync<T>(IServiceProvider services, Func<T, bool> matches, CancellationToken token,
        string collection = WorkforceConstants.CollectionName)
        where T : class
    {
        var session = services.GetRequiredService<ISession>();
        await foreach (var item in session.Query<T>(collection: collection).ToAsyncEnumerable(token))
        {
            if (matches(item))
            {
                return true;
            }
        }

        return false;
    }

    // Asking for a schema needs the resolver: only serializing fills it in.
    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web)
    {
        TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) },
    };

    private sealed class Setting<T>(string kind, Permission permission, string[] fields, Func<IServiceProvider, ICatalogManager<T>> resolve) : IWorkforceSetting
        where T : CatalogItem, new()
    {
        // Only explicitly registered properties participate in the schema, response and patch.
        private readonly Dictionary<string, PropertyInfo> _fields = fields.ToDictionary(
            JsonNamingPolicy.CamelCase.ConvertName, name => typeof(T).GetProperty(name), StringComparer.Ordinal);

        public string Kind { get; } = kind;

        public async Task<object> ExecuteAsync(IServiceProvider services, ClaimsPrincipal user, string operation, string id, JsonObject values, CancellationToken token)
        {
            if (user.Identity?.IsAuthenticated != true || !await services.GetRequiredService<IAuthorizationService>().AuthorizeAsync(user, permission))
            {
                return "You cannot manage this workforce setting.";
            }

            var manager = resolve?.Invoke(services);
            var coverage = manager == null ? services.GetRequiredService<ICoverageService>() : null;
            T current = null;
            if (id != null)
            {
                current = manager == null
                    ? (T)(object)await coverage.FindRequirementAsync(id, token)
                    : await manager.FindByIdAsync(id, token);
                if (current == null || !await InScopeAsync(services, user, current, token))
                {
                    return "Setting unavailable.";
                }
            }

            if (operation == "get")
            {
                var properties = new JsonObject();
                foreach (var (key, field) in _fields)
                {
                    properties[key] = _json.GetJsonSchemaAsNode(field.PropertyType);
                }

                return new { Kind, id, values = Project(current), schema = new { type = "object", properties, additionalProperties = false } };
            }

            if (operation == "delete")
            {
                if (current == null)
                {
                    return "Choose an existing setting.";
                }

                foreach (var usage in services.GetServices<IWorkforceSettingUsage>())
                {
                    if (await usage.IsUsedAsync(services, Kind, id, token))
                    {
                        return "This setting is still in use. Remove its references or disable it instead.";
                    }
                }

                var deleted = manager == null ? await coverage.DeleteRequirementAsync(id, token) : await manager.DeleteAsync(current, token);
                return new { Kind, id, deleted };
            }

            if (operation != "save" || values == null || values.Count == 0 || values.Any(pair => !_fields.ContainsKey(pair.Key)))
            {
                return "Supply only editable values from getWorkforceSetting.";
            }

            var candidate = current == null
                ? manager == null ? new T() : await manager.NewAsync(cancellationToken: token)
                : JsonSerializer.SerializeToElement(current).Deserialize<T>();
            foreach (var (key, node) in values)
            {
                var field = _fields[key];
                try
                {
                    if (node == null && (field.PropertyType.IsValueType && Nullable.GetUnderlyingType(field.PropertyType) == null ||
                        field.PropertyType != typeof(string) && !field.PropertyType.IsValueType))
                    {
                        return $"Supply a value for {key}.";
                    }

                    field.SetValue(candidate, node?.Deserialize(field.PropertyType, _json));
                }
                catch (JsonException)
                {
                    return $"Check the value of {key} against getWorkforceSetting.";
                }
            }

            if (!await InScopeAsync(services, user, candidate, token))
            {
                return "Choose a team you manage.";
            }

            if (manager == null)
            {
                var result = await coverage.SaveRequirementAsync((CoverageRequirement)(object)candidate, token);
                return result.Succeeded ? new { Kind, id = result.Value.ItemId, values = Project((T)(object)result.Value) } : string.Join(" ", result.Errors);
            }

            var validation = await manager.ValidateAsync(candidate, token);
            if (!validation.Succeeded)
            {
                return string.Join(" ", validation.Errors.Select(error => error.ErrorMessage));
            }

            if (current == null)
            {
                await manager.CreateAsync(candidate, token);
            }
            else
            {
                foreach (var key in values.Select(pair => pair.Key))
                {
                    var field = _fields[key];
                    field.SetValue(current, field.GetValue(candidate));
                }

                await manager.UpdateAsync(current, cancellationToken: token);
            }

            var saved = current ?? candidate;
            return new { Kind, id = saved.ItemId, values = Project(saved) };
        }

        private JsonObject Project(T item)
        {
            if (item == null)
            {
                return null;
            }

            var values = new JsonObject();
            foreach (var (key, field) in _fields)
            {
                values[key] = JsonSerializer.SerializeToNode(field.GetValue(item), field.PropertyType, _json);
            }

            return values;
        }

        private static async Task<bool> InScopeAsync(IServiceProvider services, ClaimsPrincipal user, T item, CancellationToken token)
        {
            if (item is not ShiftPattern && item is not CoverageRequirement)
            {
                return true;
            }

            var team = item is ShiftPattern pattern ? pattern.TeamId : ((CoverageRequirement)(object)item).TeamId;
            var scope = await services.GetRequiredService<IWorkforceScopeService>().GetManagedScopeAsync(user, token);
            return !string.IsNullOrEmpty(team) && scope.Covers(team);
        }
    }
}
