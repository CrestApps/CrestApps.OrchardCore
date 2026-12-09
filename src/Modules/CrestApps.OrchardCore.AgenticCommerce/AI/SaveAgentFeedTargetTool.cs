using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.AgenticCommerce.Feeds;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Core.Security;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore;
using OrchardCore.Entities;
using OrchardCore.Security.Permissions;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.AgenticCommerce.AI;

/// <summary>
/// Adds, changes or removes an ACP feed API target of the Agent feeds settings, with the page's rules
/// (<see cref="AcpFeedTargetRules"/>). The target's key (bearer token) is never taken or shown: it is entered on the page,
/// a changed target keeps its key, and a target can only be on once it has one. It needs <c>ManageAgentFeeds</c>, as the
/// page. The settings page's list of targets holds a secret in each row, which <c>updateSiteSettings</c> cannot post, so
/// this tool changes one target.
/// </summary>
internal sealed class SaveAgentFeedTargetTool : AgenticCommerceAdminToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "saveAgentFeedTarget";

    private static readonly JsonElement _jsonSchema = Schema("""
        {
          "type": "object",
          "properties": {
            "targetId": { "type": "string", "description": "The id of the target to change or remove, from getAgentFeedStatus. Leave it out to add a target." },
            "remove": { "type": "boolean", "description": "true to remove the target; the other arguments are then ignored." },
            "name": { "type": "string", "description": "The target's name; its address when left empty." },
            "baseUrl": { "type": "string", "description": "The feed API's https address, such as https://api.example.com/acp. Required for a new target." },
            "feedId": { "type": "string", "description": "The feed's id at the API, when it asks for one." },
            "targetCountry": { "type": "string", "description": "The two-letter country the feed is for, such as US." },
            "currency": { "type": "string", "description": "The three-letter currency of the feed's prices; empty for the store's currency." },
            "enabled": { "type": "boolean", "description": "Whether the feed is pushed to the target. A target needs its key, entered on the Agent feeds page, before it can be on; a new target is added off." }
          },
          "additionalProperties": false
        }
        """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Adds, changes or removes an ACP feed API target of the agent product feed: name, address, feed id, country, currency and whether it is on. The key is entered on the page only.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => AgentFeedPermissions.ManageAgentFeeds;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var siteService = services.GetRequiredService<ISiteService>();
        var site = await siteService.LoadSiteSettingsAsync();
        var settings = site.GetOrCreate<AgentFeedSettings>();
        var targets = settings.FeedApiTargets ?? [];
        var targetId = ReadString(arguments, "targetId");
        var existing = targetId is null ? null : targets.FirstOrDefault(target => target.Id == targetId);

        if (targetId is not null && existing is null)
        {
            return $"Nothing was saved: no feed API target has the id '{targetId}'. Use getAgentFeedStatus for the targets, or leave targetId out to add one.";
        }

        if (ReadBool(arguments, "remove") == true)
        {
            if (existing is null)
            {
                return "Nothing was removed: give the targetId of the target to remove.";
            }

            settings.FeedApiTargets = targets.Where(target => target.Id != existing.Id).ToList();
            site.Put(settings);
            await siteService.UpdateSiteSettingsAsync(site);

            return AIModuleTools.Json(new
            {
                targetId = existing.Id,
                removed = true,
                message = $"The feed API target {existing.Name} was removed; the feed is no longer pushed to it.",
            });
        }

        var row = new AcpFeedTargetViewModel
        {
            Id = existing?.Id,
            Name = arguments.ContainsKey("name") ? ReadString(arguments, "name") : existing?.Name,
            BaseUrl = arguments.ContainsKey("baseUrl") ? ReadString(arguments, "baseUrl") : existing?.BaseUrl,
            FeedId = arguments.ContainsKey("feedId") ? ReadString(arguments, "feedId") : existing?.FeedId,
            TargetCountry = arguments.ContainsKey("targetCountry") ? ReadString(arguments, "targetCountry") : existing?.TargetCountry,
            Currency = arguments.ContainsKey("currency") ? ReadString(arguments, "currency") : existing?.Currency,
            Enabled = ReadBool(arguments, "enabled") ?? existing?.Enabled ?? false,
        };

        if (existing is null && string.IsNullOrWhiteSpace(row.BaseUrl))
        {
            return "Nothing was saved: a new target needs the feed API's https address (baseUrl).";
        }

        // The target is changed on a copy, so a refused change leaves the stored settings as they were.
        var target = existing is null
            ? new AcpFeedTarget { Id = IdGenerator.GenerateId() }
            : new AcpFeedTarget { Id = existing.Id, BearerToken = existing.BearerToken };
        var errors = services.GetRequiredService<AcpFeedTargetRules>().Apply(target, row);

        if (errors.Count > 0)
        {
            var hint = errors.Any(error => error.Field == nameof(AcpFeedTargetViewModel.BearerToken))
                ? " The key is entered on the Agent feeds settings page; save the target with enabled false and turn it on there."
                : string.Empty;

            return $"Nothing was saved: {string.Join(" ", errors.Select(error => error.Message))}{hint}";
        }

        settings.FeedApiTargets = existing is null
            ? [.. targets, target]
            : targets.Select(item => item.Id == existing.Id ? target : item).ToList();
        site.Put(settings);
        await siteService.UpdateSiteSettingsAsync(site);

        return AIModuleTools.Json(new
        {
            targetId = target.Id,
            created = existing is null,
            name = target.Name,
            baseUrl = target.BaseUrl,
            feedId = target.FeedId,
            targetCountry = target.TargetCountry,
            currency = target.Currency,
            enabled = target.Enabled,
            hasKey = ProtectedSettingExtensions.HasSecret(target.BearerToken),
            message = existing is null
                ? "The feed API target was added, off. Enter its key on the Agent feeds settings page and turn it on there."
                : "The feed API target was saved. Run pushAgentFeeds to push the feed now.",
        });
    }
}
