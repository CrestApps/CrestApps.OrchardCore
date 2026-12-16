using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;
using static CrestApps.OrchardCore.TimeTracker.AI.TimeTrackerTools;
using YesSqlSession = global::YesSql.ISession;

namespace CrestApps.OrchardCore.TimeTracker.AI;

internal sealed class DeleteTimeTrackerSettingTool : TimeTrackerToolBase
{
    public const string ToolName = "deleteTimeTrackerSetting";

    public override string Name => ToolName;

    public override string Description => "Removes a time category or disables a stage so its recorded time remains.";

    protected override Permission Permission => TimeTrackerPermissions.ManageTimeTrackerSettings;

    public override JsonElement JsonSchema { get; } = Schema("""
        {"type":"object","properties":{"kind":{"enum":["timeStage","timeCategory"]},"id":{"type":"string"}},"required":["kind","id"],"additionalProperties":false}
        """);

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var id = Read(arguments, "id");
        var stages = services.GetRequiredService<ITimeStageManager>();
        var categories = services.GetRequiredService<ITimeCategoryManager>();
        if (id is not null && Read(arguments, "kind") == "timeStage" && await stages.FindByIdAsync(id, cancellationToken) is { } stage)
        {
            stage.Enabled = false;
            await stages.UpdateAsync(stage, cancellationToken: cancellationToken);
            return "Stage disabled. Recorded time was retained.";
        }

        if (id is not null && Read(arguments, "kind") == "timeCategory" && await categories.FindByIdAsync(id, cancellationToken) is { } category)
        {
            if ((await stages.GetAllAsync(cancellationToken)).Any(item => item.CategoryIds?.Contains(id) == true))
            {
                return "Remove the category from its stages first.";
            }

            return await categories.DeleteAsync(category, cancellationToken) ? "Category removed." : "Category could not be removed.";
        }

        return "Setting unavailable.";
    }
}

internal sealed class SaveTimeTrackerSettingTool : TimeTrackerToolBase
{
    public const string ToolName = "saveTimeTrackerSetting";

    public override string Name => ToolName;

    public override string Description => "Creates or edits a timeStage or timeCategory. Omit id to create. A supplied categoryIds list replaces all stage categories.";

    protected override Permission Permission => TimeTrackerPermissions.ManageTimeTrackerSettings;

    public override JsonElement JsonSchema { get; } = Schema("""
        {"type":"object","properties":{
          "kind":{"enum":["timeStage","timeCategory"]},"id":{"type":"string"},"name":{"type":"string"},
          "code":{"type":"string"},"color":{"type":"string"},"position":{"type":"integer"},"enabled":{"type":"boolean"},
          "categoryIds":{"type":"array","items":{"type":"string"}},"selfService":{"type":"boolean"},"factor":{"type":"number"}
        },"required":["kind"],"additionalProperties":false}
        """);

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var kind = Read(arguments, "kind");
        var id = Read(arguments, "id");
        var categories = services.GetRequiredService<ITimeCategoryManager>();
        var position = ReadInt(arguments, "position");
        var enabled = ReadBool(arguments, "enabled");
        if (arguments.ContainsKey("id") && id is null || arguments.ContainsKey("position") && position is null ||
            arguments.ContainsKey("enabled") && enabled is null || arguments.Keys.Any(key => !JsonSchema.GetProperty("properties").TryGetProperty(key, out _)))
        {
            return "Check the setting id, position, enabled flag and field names.";
        }

        if (kind == "timeStage" && !arguments.ContainsKey("factor"))
        {
            var stages = services.GetRequiredService<ITimeStageManager>();
            var item = id is null ? await stages.NewAsync(cancellationToken: cancellationToken) : await stages.FindByIdAsync(id, cancellationToken);
            if (item is null)
            {
                return "Stage unavailable.";
            }

            if (arguments.ContainsKey("selfService") && ReadBool(arguments, "selfService") is null)
            {
                return "Supply true or false for selfService.";
            }

            if (arguments.TryGetValue("categoryIds", out var input))
            {
                string[] ids;
                try
                {
                    ids = JsonSerializer.SerializeToElement(input).Deserialize<string[]>();
                }
                catch (JsonException)
                {
                    return "Supply a list of category ids.";
                }

                if (ids is null || ids.Except((await categories.GetAllAsync(cancellationToken)).Select(category => category.ItemId)).Any())
                {
                    return "Choose existing categories.";
                }

                item.CategoryIds = [.. ids.Distinct(StringComparer.Ordinal)];
            }

            item.SelfService = ReadBool(arguments, "selfService") ?? item.SelfService;
            item.Name = arguments.ContainsKey("name") ? Read(arguments, "name") : item.Name;
            item.Code = arguments.ContainsKey("code") ? Read(arguments, "code")?.ToUpperInvariant() : item.Code;
            item.Color = arguments.ContainsKey("color") ? Read(arguments, "color") : item.Color;
            item.Position = position ?? item.Position;
            item.Enabled = enabled ?? item.Enabled;
            var validation = await stages.ValidateAsync(item, cancellationToken);
            if (!validation.Succeeded)
            {
                Forget(services, item, isNew: id is null);

                return string.Join(" ", validation.Errors.Select(error => error.ErrorMessage));
            }

            if (id is null)
            {
                await stages.CreateAsync(item, cancellationToken);
            }
            else
            {
                await stages.UpdateAsync(item, cancellationToken: cancellationToken);
            }

            return TimeTrackerTools.Json(new { id = item.ItemId, item.Name });
        }

        if (kind == "timeCategory" && !arguments.ContainsKey("categoryIds") && !arguments.ContainsKey("selfService"))
        {
            var item = id is null ? await categories.NewAsync(cancellationToken: cancellationToken) : await categories.FindByIdAsync(id, cancellationToken);
            if (item is null)
            {
                return "Category unavailable.";
            }

            if (arguments.ContainsKey("factor"))
            {
                if (!decimal.TryParse(Read(arguments, "factor"), NumberStyles.Float, CultureInfo.InvariantCulture, out var factor))
                {
                    return "Supply a numeric factor.";
                }

                item.Factor = factor;
            }

            item.Name = arguments.ContainsKey("name") ? Read(arguments, "name") : item.Name;
            item.Code = arguments.ContainsKey("code") ? Read(arguments, "code")?.ToUpperInvariant() : item.Code;
            item.Color = arguments.ContainsKey("color") ? Read(arguments, "color") : item.Color;
            item.Position = position ?? item.Position;
            item.Enabled = enabled ?? item.Enabled;
            var validation = await categories.ValidateAsync(item, cancellationToken);
            if (!validation.Succeeded)
            {
                Forget(services, item, isNew: id is null);

                return string.Join(" ", validation.Errors.Select(error => error.ErrorMessage));
            }

            if (id is null)
            {
                await categories.CreateAsync(item, cancellationToken);
            }
            else
            {
                await categories.UpdateAsync(item, cancellationToken: cancellationToken);
            }

            return TimeTrackerTools.Json(new { id = item.ItemId, item.Name });
        }

        return "Use timeStage for categoryIds and selfService, or timeCategory for factor.";
    }

    // A refused change is forgotten, so a later change in the same chat message reads the record as stored.
    private static void Forget(IServiceProvider services, object record, bool isNew)
    {
        if (!isNew)
        {
            services.GetService<YesSqlSession>()?.Detach(record, TimeTrackerConstants.CollectionName);
        }
    }
}
